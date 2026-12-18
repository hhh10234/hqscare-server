using System.Runtime.ExceptionServices;
using HQSCare.Api.Errors;
using HQSCare.Api.Filters;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.OutputContracts;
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
    private const int MaximumEnvelopeBytes = 10_100_000;
    private const int ReadBufferSize = 8192;

    [HttpPost("/api/contract-document-uploads")]
    [DisableFormValueModelBinding]
    [RequestSizeLimit(MaximumEnvelopeBytes)]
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
        if (Request.ContentLength > MaximumEnvelopeBytes) { return UploadProblem(413, ApiErrorCodes.PayloadTooLarge); }

        using var envelope = new BoundedUploadEnvelope(Request.Body);
        StageContractDocumentInput? input = null;
        IActionResult? error = null;
        ExceptionDispatchInfo? parserFailure = null;
        try
        {
            try
            {
                (input, error) = await ParseMultipartAsync(boundary, envelope, ct);
            }
            catch (Exception exception) when (!envelope.TransportReadFailed && exception is not UploadEnvelopeTooLargeException)
            {
                parserFailure = ExceptionDispatchInfo.Capture(exception);
            }

            // The raw request size and transport errors take precedence over multipart errors.
            await envelope.ReadToEndAsync(ct);
            parserFailure?.Throw();
        }
        catch (UploadEnvelopeTooLargeException)
        {
            return UploadProblem(413, ApiErrorCodes.PayloadTooLarge);
        }

        if (error is not null) { return error; }
        var result = await uploads.StageAsync(input!, ct);
        return HandleCreatedResult(result, result.IsSuccess ? $"/api/contract-document-uploads/{result.Value.Id}" : null);
    }

    private async Task<(StageContractDocumentInput? Input, IActionResult? Error)> ParseMultipartAsync(
        string boundary, BoundedUploadEnvelope envelope, CancellationToken ct)
    {
        var reader = new MultipartReader(boundary, envelope)
        {
            HeadersCountLimit = 8,
            HeadersLengthLimit = 8192,
            BodyLengthLimit = MaximumEnvelopeBytes
        };
        var buffer = new byte[ReadBufferSize];
        var fields = new Dictionary<string, string>(StringComparer.Ordinal);
        byte[]? bytes = null;
        string? fileName = null;
        string? fileContentType = null;
        var count = 0;
        int read;
        try
        {
            MultipartSection? section;
            while ((section = await reader.ReadNextSectionAsync(ct)) is not null)
            {
                if (++count > 3 || !ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var disposition) ||
                    !string.Equals(disposition.DispositionType.Value, "form-data", StringComparison.OrdinalIgnoreCase)) { return (null, InvalidInput("body")); }
                var name = HeaderUtilities.RemoveQuotes(disposition.Name).Value;
                if (name == "file")
                {
                    if (bytes is not null) { return (null, InvalidInput("file")); }
                    fileName = HeaderUtilities.RemoveQuotes(disposition.FileNameStar.HasValue ? disposition.FileNameStar : disposition.FileName).Value;
                    fileContentType = section.ContentType;
                    if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > 1024 || string.IsNullOrWhiteSpace(fileContentType)) { return (null, InvalidInput("file")); }
                    using var file = new MemoryStream();
                    while ((read = await section.Body.ReadAsync(buffer, ct)) != 0)
                    {
                        if (file.Length + read > 10_000_000) { return (null, UploadProblem(413, ApiErrorCodes.PayloadTooLarge)); }
                        await file.WriteAsync(buffer.AsMemory(0, read), ct);
                    }
                    bytes = file.ToArray();
                }
                else
                {
                    if (name is not ("purpose" or "targetContractId") || fields.ContainsKey(name)) { return (null, InvalidInput("body")); }
                    using var field = new MemoryStream();
                    while ((read = await section.Body.ReadAsync(buffer, ct)) != 0)
                    {
                        if (field.Length + read > 512) { return (null, InvalidInput(name)); }
                        await field.WriteAsync(buffer.AsMemory(0, read), ct);
                    }
                    var value = System.Text.Encoding.UTF8.GetString(field.ToArray());
                    if (value.Length > 128) { return (null, InvalidInput(name)); }
                    fields.Add(name, value);
                }
            }
        }
        catch (Exception exception) when (!envelope.TransportReadFailed && (exception is InvalidDataException or IOException))
        { return (null, InvalidInput("body")); }
        if (bytes is null || fileName is null || fileContentType is null) { return (null, InvalidInput("file")); }
        if (!fields.TryGetValue("purpose", out var purposeText) || !Enum.TryParse<ContractDocumentPurpose>(purposeText, false, out var purpose) ||
            !Enum.IsDefined(purpose) || purposeText != purpose.ToString()) { return (null, InvalidInput("purpose")); }
        Guid? target = null;
        if (fields.TryGetValue("targetContractId", out var targetText))
        {
            if (!Guid.TryParse(targetText, out var parsed) || parsed == Guid.Empty) { return (null, InvalidInput("targetContractId")); }
            target = parsed;
        }
        return (new StageContractDocumentInput(bytes, fileName, fileContentType, purpose, target), null);
    }

    [HttpGet("/api/contract-document-uploads/{id:guid}")]
    [ProducesResponseType<StagedContractUploadReceipt>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetReceiptAsync(Guid id, [FromServices] IStagedContractUploads uploads, CancellationToken ct) =>
        HandleResult(await uploads.GetReceiptAsync(id, ct));

    private sealed class UploadEnvelopeTooLargeException : Exception;

    private sealed class BoundedUploadEnvelope(Stream source) : Stream
    {
        private readonly byte[] _readBuffer = new byte[ReadBufferSize];
        private int _bytesRead;
        private int _available;
        private int _offset;
        private bool _endOfStream;

        public bool TransportReadFailed { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public async Task ReadToEndAsync(CancellationToken ct)
        {
            // Bytes already read into the buffer are included in the total.
            while (!_endOfStream)
            {
                await ReadSourceAsync(ct);
            }
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> destination, CancellationToken cancellationToken = default)
        {
            if (destination.IsEmpty) { return 0; }
            if (_offset == _available && !_endOfStream) { await ReadSourceAsync(cancellationToken); }

            var count = Math.Min(destination.Length, _available - _offset);
            _readBuffer.AsMemory(_offset, count).CopyTo(destination);
            _offset += count;
            return count;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Flush() => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        private async Task ReadSourceAsync(CancellationToken ct)
        {
            try
            {
                _available = await source.ReadAsync(_readBuffer, ct);
            }
            catch
            {
                TransportReadFailed = true;
                throw;
            }

            _offset = 0;
            _endOfStream = _available == 0;
            _bytesRead += _available;
            if (_bytesRead > MaximumEnvelopeBytes) { throw new UploadEnvelopeTooLargeException(); }
        }
    }

    private IActionResult InvalidInput(string field) => HandleResult(Result.Failure(ValidationError.FromItems(
        [new ValidationErrorItem(field, ApiErrorCodes.InvalidInput, "The multipart input is invalid.")])));
    private ObjectResult UploadProblem(int status, string code)
    {
        var problem = new ProblemDetails { Status = status, Title = "The upload request could not be accepted." };
        ProblemDetailsDefaults.Apply(problem, HttpContext, code);
        return new ObjectResult(problem) { StatusCode = status, ContentTypes = { "application/problem+json" } };
    }
}
