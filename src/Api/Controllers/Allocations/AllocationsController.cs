using HQSCare.Application.Features.Allocations.Commands.ApplyAllocation;
using HQSCare.Application.Features.Allocations.Contracts;
using HQSCare.Application.Features.Allocations.Queries.PreviewAllocation;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.CooperativeRepresentative)]
public sealed class AllocationsController : ApiControllerBase
{
    [HttpPut("/api/output-contracts/{id:guid}/allocations")]
    [ProducesResponseType<AllocationBatchResultResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ApplyAsync(Guid id, ApplyAllocationRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new ApplyAllocationCommand(id, body.Pairs, body.SnapshotToken, body.RowVersion,
            body.ConfirmBelowTarget, body.ConfirmAboveCommitment, body.Reason, body.ConfirmAboveTarget), ct));

    [HttpPost("/api/output-contracts/{id:guid}/allocations/preview")]
    [ProducesResponseType<AllocationPreviewResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> PreviewAsync(Guid id, AllocationPreviewRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new PreviewAllocationQuery(id, body.Pairs), ct));
}
