using HQSCare.Application.Features.InputCoordination.Commands.UploadCoordinationDocument;
using HQSCare.Application.Features.InputCoordination.DTOs;
using HQSCare.Application.Features.InputCoordination.Queries.DownloadCoordinationDocument;
using HQSCare.Application.Features.InputCoordination.Queries.GetCoordinationDocuments;
using HQSCare.Application.Common.Models;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

public sealed record UploadCoordinationDocumentRequest(string? FileName, byte[]? Content);

[Authorize(Roles = Roles.CooperativeRepresentative + "," + Roles.OrchardOwner)]
[Route("api/input-documents/{targetType}/{targetId:guid}")]
public sealed class CoordinationDocumentsController : ApiControllerBase
{
    [HttpGet(Name = "CoordinationDocuments_GetPaged")]
    [ProducesResponseType(typeof(PaginatedList<CoordinationDocumentDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPagedAsync([FromRoute] string targetType, [FromRoute] Guid targetId,
        [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        HandleResult(await Sender.Send(new GetCoordinationDocumentsQuery(targetType, targetId, pageNumber, pageSize), ct));

    [HttpPost(Name = "CoordinationDocuments_Upload")]
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [ProducesResponseType(typeof(CoordinationDocumentDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UploadAsync([FromRoute] string targetType, [FromRoute] Guid targetId,
        [FromBody] UploadCoordinationDocumentRequest request, CancellationToken ct)
    {
        var result = await Sender.Send(new UploadCoordinationDocumentCommand(targetType, targetId, request.FileName, request.Content), ct);
        if (result.IsFailure)
        {
            return HandleResult(result);
        }
        return CreatedAtRoute("CoordinationDocuments_Download", new { targetType, targetId, id = result.Value.Id }, result.Value);
    }

    [HttpGet("{id:guid}", Name = "CoordinationDocuments_Download")]
    [ProducesResponseType(typeof(byte[]), StatusCodes.Status200OK, "application/pdf", "image/png", "image/jpeg")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadAsync([FromRoute] string targetType, [FromRoute] Guid targetId, [FromRoute] Guid id, CancellationToken ct)
    {
        var result = await Sender.Send(new DownloadCoordinationDocumentQuery(targetType, targetId, id), ct);
        if (result.IsFailure)
        {
            return HandleResult(result);
        }
        return File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }
}
