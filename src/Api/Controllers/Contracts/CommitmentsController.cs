using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Commitments.Commands.SubmitCommitments;
using HQSCare.Application.Features.Commitments.Commands.ReconfirmCommitment;
using HQSCare.Application.Features.Commitments.Commands.ReviseCommitment;
using HQSCare.Application.Features.Commitments.Commands.WithdrawCommitment;
using HQSCare.Application.Features.Commitments.Contracts;
using HQSCare.Application.Features.Commitments.Queries.GetCommitment;
using HQSCare.Application.Features.Commitments.Queries.GetCommitments;
using HQSCare.Domain.Constants;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HQSCare.Api.Controllers;

[Authorize(Roles = Roles.OrchardOwner)]
public sealed class CommitmentsController : ApiControllerBase
{
    [HttpPost("/api/orchards/{orchardId:guid}/output-commitments")]
    [ProducesResponseType<CommitmentBatchResultResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SubmitAsync(Guid orchardId, SubmitCommitmentsRequest body, CancellationToken ct)
    {
        var result = await Sender.Send(new SubmitCommitmentsCommand(orchardId, body.Items, body.ConfirmAboveExpectedYield), ct);
        return HandleCreatedResult(result, $"/api/orchards/{orchardId}/output-commitments");
    }

    [HttpPut("/api/orchards/{orchardId:guid}/output-commitments/{id:guid}")]
    [ProducesResponseType<CommitmentMutationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ReviseAsync(Guid orchardId, Guid id, ReviseCommitmentRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new ReviseCommitmentCommand(orchardId, id, body.Quantity, body.Notes, body.Reason, body.RowVersion,
            body.TermsVersion, body.ConfirmAboveExpectedYield), ct));

    // UC-090: accept the item's current terms after the cooperative changed them (AMENDMENT-v0.6 §2).
    [HttpPost("/api/orchards/{orchardId:guid}/output-commitments/{id:guid}/reconfirm")]
    [ProducesResponseType<CommitmentMutationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ReconfirmAsync(Guid orchardId, Guid id, ReconfirmCommitmentRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new ReconfirmCommitmentCommand(orchardId, id, body.TermsVersion, body.Quantity, body.RowVersion,
            body.ConfirmAboveExpectedYield), ct));

    [HttpPost("/api/orchards/{orchardId:guid}/output-commitments/{id:guid}/withdraw")]
    [ProducesResponseType<CommitmentMutationResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> WithdrawAsync(Guid orchardId, Guid id, WithdrawCommitmentRequest body, CancellationToken ct) =>
        HandleResult(await Sender.Send(new WithdrawCommitmentCommand(orchardId, id, body.Reason, body.RowVersion), ct));

    [HttpGet("/api/orchards/{orchardId:guid}/output-commitments/{id:guid}")]
    [ProducesResponseType<OutputCommitmentDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetByIdAsync(Guid orchardId, Guid id, CancellationToken ct) =>
        HandleResult(await Sender.Send(new GetCommitmentQuery(orchardId, id), ct));

    [HttpGet("/api/orchards/{orchardId:guid}/output-commitments")]
    [ProducesResponseType<PaginatedList<OutputCommitmentDetailResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPagedAsync(Guid orchardId, [FromQuery] Guid? supplyRequestItemId,
        [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default) =>
        HandleResult(await Sender.Send(new GetCommitmentsQuery(orchardId, supplyRequestItemId, pageNumber, pageSize), ct));
}
