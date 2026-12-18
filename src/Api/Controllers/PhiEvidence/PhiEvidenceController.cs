using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.PhiEvidence.Commands.CorrectPhiEvidence;
using HQSCare.Application.Features.PhiEvidence.Commands.ReviewPhiEvidence;
using HQSCare.Application.Features.PhiEvidence.Commands.SubmitPhiEvidence;
using HQSCare.Application.Features.PhiEvidence.Contracts;
using HQSCare.Application.Features.PhiEvidence.Queries.GetPhiEvidence;
using HQSCare.Application.Features.PhiEvidence.Queries.ListPhiEvidence;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize]
[Route("api/crop-seasons/{cropSeasonId:guid}/phi-evidence")]
public sealed class PhiEvidenceController : ApiControllerBase
{
    [Authorize(Roles = Roles.OrchardOwner + "," + Roles.CooperativeRepresentative)]
    [HttpGet(Name = "PhiEvidence_GetList")]
    [ProducesResponseType(typeof(PaginatedList<PhiEvidenceItemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetListAsync(
        [FromRoute] Guid cropSeasonId,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default) =>
        HandleResult(await Sender.Send(new ListPhiEvidenceQuery(cropSeasonId, pageNumber, pageSize), ct));

    [Authorize(Roles = Roles.OrchardOwner + "," + Roles.CooperativeRepresentative)]
    [HttpGet("{evidenceId:guid}", Name = "PhiEvidence_GetById")]
    [ProducesResponseType(typeof(PhiEvidenceDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync([FromRoute] Guid cropSeasonId, [FromRoute] Guid evidenceId, CancellationToken ct) =>
        HandleResult(await Sender.Send(new GetPhiEvidenceQuery(cropSeasonId, evidenceId), ct));

    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpPost(Name = "PhiEvidence_Submit")]
    [ProducesResponseType(typeof(PhiEvidenceMutationResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> SubmitAsync([FromRoute] Guid cropSeasonId, [FromBody] SubmitPhiEvidenceRequest request, CancellationToken ct)
    {
        var command = new SubmitPhiEvidenceCommand(cropSeasonId, request.Kind, request.DeliveryLotId,
            request.InputProductId, request.TaskResourceId, request.Content);
        var result = await Sender.Send(command, ct);
        var location = result.IsSuccess ? $"/api/crop-seasons/{cropSeasonId}/phi-evidence/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpPut("{evidenceId:guid}", Name = "PhiEvidence_Correct")]
    [ProducesResponseType(typeof(PhiEvidenceMutationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CorrectAsync(
        [FromRoute] Guid cropSeasonId, [FromRoute] Guid evidenceId, [FromBody] CorrectPhiEvidenceRequest request, CancellationToken ct) =>
        HandleResult(await Sender.Send(new CorrectPhiEvidenceCommand(cropSeasonId, evidenceId, request.RowVersion, request.Content), ct));

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("{evidenceId:guid}/reviews", Name = "PhiEvidence_Review")]
    [ProducesResponseType(typeof(PhiEvidenceMutationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> ReviewAsync(
        [FromRoute] Guid cropSeasonId, [FromRoute] Guid evidenceId, [FromBody] ReviewPhiEvidenceRequest request, CancellationToken ct) =>
        HandleResult(await Sender.Send(new ReviewPhiEvidenceCommand(cropSeasonId, evidenceId, request.Version, request.Verified, request.Reason), ct));
}
