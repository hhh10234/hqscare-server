using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.VarietyLifecycles.Commands.AcknowledgeProtocolAdoption;
using HQSCare.Application.Features.VarietyLifecycles.Commands.CreateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Commands.DeleteVarietyLifecycleDraft;
using HQSCare.Application.Features.VarietyLifecycles.Commands.ReviewProtocolException;
using HQSCare.Application.Features.VarietyLifecycles.Commands.UpdateVarietyLifecycle;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetPendingProtocolExceptions;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleByVariety;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleDetail;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecyclesPaged;
using HQSCare.Application.Features.VarietyLifecycles.Queries.GetVarietyLifecycleVersions;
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
        var result = await Sender.Send(
            new CreateVarietyLifecycleCommand(
                request.VarietyId,
                request.EffectiveDate,
                request.Stages,
                request.ProtocolCode,
                request.ProtocolName,
                request.StandardCode,
                request.StandardVersion,
                request.TechnicalReference,
                request.ScopeType,
                request.DesignatedOrchardIds,
                request.PublishImmediately,
                request.ApproverTechnicalTitle,
                request.ApproverCredentialRef,
                request.ChangeSummary),
            cancellationToken);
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
        var command = new UpdateVarietyLifecycleCommand(
            id,
            request.EffectiveDate,
            request.RowVersion,
            request.Reason,
            request.Stages,
            request.ProtocolName,
            request.StandardCode,
            request.StandardVersion,
            request.TechnicalReference,
            request.ScopeType,
            request.DesignatedOrchardIds,
            request.PublishImmediately,
            request.ApproverTechnicalTitle,
            request.ApproverCredentialRef,
            request.ChangeSummary);

        var result = await Sender.Send(command, cancellationToken);
        return HandleResult(result);
    }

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
    public async Task<IActionResult> GetPagedAsync(
        [FromQuery] Guid? varietyId,
        [FromQuery] ProtocolLifecycleStatus? status = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var query = new GetVarietyLifecyclesPagedQuery(varietyId, pageNumber, pageSize, status);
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
        CancellationToken cancellationToken)
    {
        var result = await Sender.Send(new GetVarietyLifecycleVersionsQuery(id), cancellationToken);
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
}
