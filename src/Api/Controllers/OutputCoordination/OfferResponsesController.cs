using HQSCare.Application.Features.OfferResponses;
using HQSCare.Application.Features.OfferResponses.Commands.CloseRegistration;
using HQSCare.Application.Features.OfferResponses.Commands.DecideCommitmentAdjustment;
using HQSCare.Application.Features.OfferResponses.Commands.RequestCommitmentAdjustment;
using HQSCare.Application.Features.OfferResponses.Commands.RespondToAllocation;
using HQSCare.Application.Features.OfferResponses.Commands.RespondToSupplementary;
using HQSCare.Application.Features.OfferResponses.Queries.GetContractAdjustments;
using HQSCare.Application.Features.OfferResponses.Queries.GetContractAllocations;
using HQSCare.Application.Features.OfferResponses.Queries.GetOrchardAllocations;
using HQSCare.Application.Features.SupplyRequests.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

// AMENDMENT-v0.8 B1-B4: closing registration, orchard answers to allocations and supplementary requests, commitment adjustments.
[Authorize]
public sealed class OfferResponsesController : ApiControllerBase
{
    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/supply-requests/{id:guid}/close-registration")]
    [ProducesResponseType<SupplyRequestMutationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CloseRegistrationAsync(Guid id, CloseRegistrationBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new CloseRegistrationCommand(id, body.RowVersion), ct));

    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpGet("/api/orchards/{orchardId:guid}/allocations")]
    [ProducesResponseType<IReadOnlyList<OrchardAllocationResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetOrchardAllocationsAsync(Guid orchardId, [FromQuery] OfferResponseStatus? responseStatus, CancellationToken ct) =>
        HandleResult(await Sender.Send(new GetOrchardAllocationsQuery(orchardId, responseStatus), ct));

    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpPost("/api/orchards/{orchardId:guid}/allocations/{id:guid}/response")]
    [ProducesResponseType<OfferResultResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RespondToAllocationAsync(Guid orchardId, Guid id, AllocationResponseBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new RespondToAllocationCommand(orchardId, id, body.Action, body.Reason, body.RowVersion), ct));

    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpPost("/api/orchards/{orchardId:guid}/supplementary-requests/{id:guid}/response")]
    [ProducesResponseType<OfferResultResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RespondToSupplementaryAsync(Guid orchardId, Guid id, SupplementaryResponseBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new RespondToSupplementaryCommand(orchardId, id, body.Action, body.Reason, body.RowVersion), ct));

    [Authorize(Roles = Roles.OrchardOwner)]
    [HttpPost("/api/orchards/{orchardId:guid}/output-commitments/{id:guid}/adjustment-requests")]
    [ProducesResponseType<CommitmentAdjustmentResultResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RequestAdjustmentAsync(Guid orchardId, Guid id, AdjustmentRequestBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new RequestCommitmentAdjustmentCommand(orchardId, id, body.RequestedQuantity, body.Reason, body.RowVersion), ct));

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpGet("/api/output-contracts/{id:guid}/allocations")]
    [ProducesResponseType<IReadOnlyList<ContractAllocationResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetContractAllocationsAsync(Guid id, CancellationToken ct) =>
        HandleResult(await Sender.Send(new GetContractAllocationsQuery(id), ct));

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpGet("/api/output-contracts/{id:guid}/adjustment-requests")]
    [ProducesResponseType<IReadOnlyList<CommitmentAdjustmentResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAdjustmentsAsync(Guid id, CancellationToken ct) =>
        HandleResult(await Sender.Send(new GetContractAdjustmentsQuery(id), ct));

    [Authorize(Roles = Roles.CooperativeRepresentative)]
    [HttpPost("/api/commitment-adjustments/{id:guid}/decision")]
    [ProducesResponseType<CommitmentAdjustmentResultResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DecideAdjustmentAsync(Guid id, AdjustmentDecisionBody body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new DecideCommitmentAdjustmentCommand(id, body.Decision, body.Note, body.RowVersion), ct));
}

public sealed record CloseRegistrationBody(byte[] RowVersion);
public sealed record AllocationResponseBody(string? Action, string? Reason, byte[] RowVersion);
public sealed record SupplementaryResponseBody(string? Action, string? Reason, byte[] RowVersion);
public sealed record AdjustmentRequestBody(decimal? RequestedQuantity, string? Reason, byte[] RowVersion);
public sealed record AdjustmentDecisionBody(string? Decision, string? Note, byte[] RowVersion);
