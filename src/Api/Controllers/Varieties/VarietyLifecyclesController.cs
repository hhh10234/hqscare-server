using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.VarietyLifecycles.Commands.AcknowledgeProtocolAdoption;
using HQSCare.Application.Features.VarietyLifecycles.Commands.DeleteVarietyLifecycleDraft;
using HQSCare.Application.Features.VarietyLifecycles.Commands.ReviewProtocolException;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Application.Features.VarietyLifecycles.Common;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetPendingProtocolExceptions;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetProtocolWriteMode;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleByVariety;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleDetail;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecyclesPaged;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleVersions;
using HQSCare.Application.Features.VarietyLifecycles.Queries.PreviewProtocol;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative + "," + Roles.OrchardOwner)]
[Route("api/variety-lifecycles")]
public sealed class VarietyLifecyclesController : ApiControllerBase
{
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpGet("write-mode", Name = "VarietyLifecycles_GetWriteMode")]
    [ActionName("GetWriteMode")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType(typeof(ProtocolWriteModeResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetWriteModeAsync([FromQuery] Guid varietyId, CancellationToken ct)
        => HandleResult(await Sender.Send(new GetProtocolWriteModeQuery(varietyId), ct));

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost(Name = "VarietyLifecycles_Create")]
    [ActionName("Create")]
    [ProducesResponseType(typeof(CreateVarietyLifecycleResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> CreateAsync(
        [FromBody] CreateVarietyLifecycleRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(request.ToCommand(), cancellationToken);
        var location = result.IsSuccess ? $"/api/variety-lifecycles/{result.Value.Id}" : null;
        return HandleCreatedResult(result, location);
    }

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPut("{id:guid}", Name = "VarietyLifecycles_Update")]
    [ActionName("Update")]
    [ProducesResponseType(typeof(VarietyLifecycleDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> UpdateAsync(
        [FromRoute] Guid id,
        [FromBody] UpdateVarietyLifecycleRequest request,
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(request.ToCommand(id), cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("preview", Name = "VarietyLifecycles_Preview")]
    [ActionName("Preview")]
    [ProducesResponseType(typeof(ProtocolImpactResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> PreviewAsync([FromBody] ProtocolImpactRequest request, CancellationToken ct)
        => HandleResult(await Sender.Send(new PreviewProtocolQuery(request), ct));

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpDelete("{id:guid}/draft", Name = "VarietyLifecycles_DeleteDraft")]
    [ActionName("DeleteDraft")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> DeleteDraftAsync(Guid id, [FromBody] DeleteVarietyLifecycleDraftRequest request, CancellationToken ct)
    {
        var result = await Sender.Send(new DeleteVarietyLifecycleDraftCommand(id, request.RowVersion), ct);
        return result.IsSuccess ? NoContent() : HandleResult(result);
    }

    [HttpGet("{id:guid}", Name = "VarietyLifecycles_GetById")]
    [ActionName("GetById")]
    [ProducesResponseType(typeof(VarietyLifecycleDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(
        [FromRoute] Guid id,
        [FromQuery] Guid? orchardId = null,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new GetVarietyLifecycleDetailQuery(id, orchardId), cancellationToken);
        return HandleResult(result);
    }

    [HttpGet("current", Name = "VarietyLifecycles_GetCurrentByVariety")]
    [ActionName("GetCurrentByVariety")]
    [ProducesResponseType(typeof(VarietyLifecycleDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> GetCurrentByVarietyAsync(
        [FromQuery] Guid varietyId,
        [FromQuery] Guid? orchardId = null,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new GetVarietyLifecycleByVarietyQuery(varietyId, orchardId), cancellationToken);
        return HandleResult(result);
    }

    [HttpGet(Name = "VarietyLifecycles_GetPaged")]
    [ActionName("GetPaged")]
    [ProducesResponseType(typeof(PaginatedList<VarietyLifecycleSummaryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> GetPagedAsync(
        [FromQuery] Guid? varietyId,
        [FromQuery] ProtocolLifecycleStatus? status = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] Guid? orchardId = null,
        CancellationToken cancellationToken = default)
    {
        var query = new GetVarietyLifecyclesPagedQuery(varietyId, pageNumber, pageSize, status, orchardId);
        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }

    [HttpGet("{id:guid}/versions", Name = "VarietyLifecycles_GetVersions")]
    [ActionName("GetVersions")]
    [ProducesResponseType(typeof(IReadOnlyList<VarietyLifecycleVersionResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetVersionsAsync(
        [FromRoute] Guid id,
        [FromQuery] Guid? orchardId = null,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new GetVarietyLifecycleVersionsQuery(id, orchardId), cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpPost("{id:guid}/acknowledge-adoption", Name = "VarietyLifecycles_AcknowledgeAdoption")]
    [ActionName("AcknowledgeAdoption")]
    [ProducesResponseType(typeof(ProtocolAdoptionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AcknowledgeAdoptionAsync(
        [FromRoute] Guid id,
        [FromQuery] Guid? memberOrchardId = null,
        CancellationToken cancellationToken = default)
    {
        var result = await Sender.Send(new AcknowledgeProtocolAdoptionCommand(id, memberOrchardId), cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpGet("exceptions", Name = "VarietyLifecycles_GetExceptions")]
    [ActionName("GetExceptions")]
    [ProducesResponseType(typeof(PaginatedList<ProtocolExceptionItemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetExceptionsAsync(
        [FromQuery] CarePlanAdjustmentApprovalStatus? approvalStatus = null,
        [FromQuery] Guid? varietyId = null,
        [FromQuery] Guid? memberOrchardId = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var query = new GetPendingProtocolExceptionsQuery(approvalStatus, varietyId, memberOrchardId, pageNumber, pageSize);
        var result = await Sender.Send(query, cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("exceptions/{adjustmentId:guid}/review", Name = "VarietyLifecycles_ReviewException")]
    [ActionName("ReviewException")]
    [ProducesResponseType(typeof(ProtocolExceptionReviewResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> ReviewExceptionAsync(
        [FromRoute] Guid adjustmentId,
        [FromBody] ReviewProtocolExceptionRequest request,
        CancellationToken cancellationToken)
    {
        var command = new ReviewProtocolExceptionCommand(
            adjustmentId,
            request.Decision,
            request.ReviewDecisionNote,
            request.ReviewerCredentialRef,
            request.RowVersion);

        var result = await Sender.Send(command, cancellationToken);
        return HandleResult(result);
    }

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("extend", Name = "VarietyLifecycles_Extend")]
    [ActionName("Extend")]
    [ProducesResponseType(typeof(GrantPreview), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status415UnsupportedMediaType)]
    public async Task<IActionResult> ExtendAsync([FromBody] ExtendProtocolCommand request, CancellationToken ct)
        => HandleResult(await Sender.Send(request, ct));
}
