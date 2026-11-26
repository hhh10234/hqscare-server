using HQSCare.Api.Errors;
using HQSCare.Api.Filters;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative)]
public sealed class ContractDocumentUploadsController : ApiControllerBase
{
    [HttpPost("/api/contract-document-uploads")]
    [DisableFormValueBinding]
    [RequestSizeLimit(10_100_000)]
    [ProducesResponseType<StagedContractUploadReceipt>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UploadAsync([FromServices] IStagedContractUploads uploads, CancellationToken ct)
    {
        if (!MediaTypeHeaderValue.TryParse(Request.ContentType, out var media) ||
            !string.Equals(media.MediaType.Value, "multipart/form-data", StringComparison.OrdinalIgnoreCase))
        { return UploadProblem(415, ApiErrorCodes.UnsupportedMediaType); }
        var boundary = HeaderUtilities.RemoveQuotes(media.Boundary).Value;
        if (string.IsNullOrWhiteSpace(boundary) || boundary.Length > 128 || boundary.Any(c => c > 127)) { return InvalidInput("body"); }
        if (Request.ContentLength > 10_100_000) { return UploadProblem(413, ApiErrorCodes.PayloadTooLarge); }
        // The endpoint buffers only the bounded request, never unbounded form or archive content.
        using var envelope = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = await Request.Body.ReadAsync(buffer, ct)) != 0)
        {
            if (envelope.Length + read > 10_100_000) { return UploadProblem(413, ApiErrorCodes.PayloadTooLarge); }
            await envelope.WriteAsync(buffer.AsMemory(0, read), ct);
        }
        envelope.Position = 0;
        var reader = new MultipartReader(boundary, envelope) { HeadersCountLimit = 8, HeadersLengthLimit = 8192, BodyLengthLimit = 10_100_000 };
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        byte[]? bytes = null;
        string? fileName = null;
        string? fileContentType = null;
        var count = 0;
        try
        {
            MultipartSection? section;
            while ((section = await reader.ReadNextSectionAsync(ct)) is not null)
            {
                if (++count > 3 || !ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition) ||
                    !string.Equals(disposition.DispositionType.Value, "form-data", StringComparison.OrdinalIgnoreCase)) { return InvalidInput("body"); }
                var name = HeaderUtilities.RemoveQuotes(disposition.Name).Value;
                if (name == "file")
                {
                    if (bytes is not null) { return InvalidInput("file"); }
                    fileName = HeaderUtilities.RemoveQuotes(disposition.FileNameStar.HasValue ? disposition.FileNameStar : disposition.FileName).Value;
                    fileContentType = section.ContentType;
                    if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > 1024 || string.IsNullOrWhiteSpace(fileContentType)) { return InvalidInput("file"); }
                    using var file = new MemoryStream();
                    while ((read = await section.Body.ReadAsync(buffer, ct)) != 0)
                    {
                        if (file.Length + read > 10_000_000) { return UploadProblem(413, ApiErrorCodes.PayloadTooLarge); }
                        await file.WriteAsync(buffer.AsMemory(0, read), ct);
                    }
                    bytes = file.ToArray();
                }
                else
                {
                    if (name is not ("purpose" or "targetContractId") || fields.ContainsKey(name)) { return InvalidInput("body"); }
                    using var field = new MemoryStream();
                    while ((read = await section.Body.ReadAsync(buffer, ct)) != 0)
                    {
                        if (field.Length + read > 512) { return InvalidInput(name); }
                        await field.WriteAsync(buffer.AsMemory(0, read), ct);
                    }
                    var value = System.Text.Encoding.UTF8.GetString(field.ToArray());
                    if (value.Length > 128) { return InvalidInput(name); }
                    fields.Add(name, value);
                }
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException)
        { return InvalidInput("body"); }
        if (bytes is null || fileName is null || fileContentType is null) { return InvalidInput("file"); }
        if (!fields.TryGetValue("purpose", out var purposeText) || !Enum.TryParse<ContractDocumentPurpose>(purposeText, false, out var purpose) ||
            !Enum.IsDefined(purpose) || purposeText != purpose.ToString()) { return InvalidInput("purpose"); }
        Guid? target = null;
        if (fields.TryGetValue("targetContractId", out var targetText))
        {
            if (!Guid.TryParse(targetText, out var parsed) || parsed == Guid.Empty) { return InvalidInput("targetContractId"); }
            target = parsed;
        }
        var result = await uploads.StageAsync(new StageContractDocumentInput(bytes, fileName, fileContentType, purpose, target), ct);
        return HandleCreatedResult(result, result.IsSuccess ? $"/api/contract-document-uploads/{result.Value.Id}" : null);
    }

    [HttpGet("/api/contract-document-uploads/{id:guid}")]
    [ProducesResponseType<StagedContractUploadReceipt>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetReceiptAsync(Guid id, [FromServices] IStagedContractUploads uploads, CancellationToken ct) =>
        HandleResult(await uploads.GetReceiptAsync(id, ct));

    private IActionResult InvalidInput(string field) => HandleResult(Result.Failure(ValidationError.FromItems(
        [new ValidationErrorItem(field, ApiErrorCodes.InvalidInput, "The multipart input is invalid.")])));
    private ObjectResult UploadProblem(int status, string code)
    {
        var problem = new ProblemDetails { Status = status, Title = "The upload request could not be accepted." };
        ProblemDetailsDefaults.Apply(problem, HttpContext, code);
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
