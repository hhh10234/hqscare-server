using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.OfferResponses.Commands.DecideCommitmentAdjustment;

internal sealed class DecideCommitmentAdjustmentCommandHandler(IOfferResponseContext context, OfferNotifier notifier,
    IChangeHistoryRepository histories, ICurrentUser actor, IClientIpProvider ip, TimeProvider clock)
    : IRequestHandler<DecideCommitmentAdjustmentCommand, Result<CommitmentAdjustmentResultResponse>>
{
    public async Task<Result<CommitmentAdjustmentResultResponse>> Handle(DecideCommitmentAdjustmentCommand command, CancellationToken ct)
    {
        var loaded = await context.GetAdjustmentAsync(command.AdjustmentId, ct);
        if (loaded is null)
        {
            return Result.Failure<CommitmentAdjustmentResultResponse>(CommitmentAdjustmentErrors.NotFound(command.AdjustmentId));
        }
        if (loaded.ContractStatus != OutputContractStatus.Open)
        {
            return Result.Failure<CommitmentAdjustmentResultResponse>(OutputContract.NotOpenError(loaded.ContractStatus));
        }
        var request = loaded.Request;
        if (!request.RowVersion.SequenceEqual(command.RowVersion))
        {
            return Result.Failure<CommitmentAdjustmentResultResponse>(CommonErrors.ConcurrencyConflict);
        }
        var now = clock.GetUtcNow();
        var approve = command.Decision == DecideCommitmentAdjustmentCommand.ApproveDecision;
        var decided = approve ? request.Approve(actor.Id, now, loaded.Delivered, command.Note) : request.Reject(actor.Id, now, command.Note);
        if (decided.IsFailure)
        {
            return Result.Failure<CommitmentAdjustmentResultResponse>(decided.Error);
        }
        if (approve)
        {
            var previous = loaded.Commitment.CommittedQuantity;
            loaded.Commitment.ApplyAdjustment(request.RequestedQuantity);
            loaded.Allocation?.ReduceTo(request.RequestedQuantity);
            await histories.AddAsync(ChangeHistory.Create("OutputCommitment", loaded.Commitment.Id, "Update", "CommittedQuantity",
                JsonSerializer.Serialize(new { CommittedQuantity = previous }),
                JsonSerializer.Serialize(new { loaded.Commitment.CommittedQuantity }), null, actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        }
        await histories.AddAsync(ChangeHistory.Create("CommitmentAdjustmentRequest", request.Id, "StatusChange", "Status,DecidedBy,DecidedAt,DecisionNote",
            JsonSerializer.Serialize(new { Status = CommitmentAdjustmentStatus.Pending }),
            JsonSerializer.Serialize(new { request.Status, request.DecidedBy, request.DecidedAt, request.DecisionNote }), null,
            actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        await notifier.ToOwnerAsync(loaded.OwnerId, approve ? "CommitmentAdjustmentApproved" : "CommitmentAdjustmentRejected",
            approve ? OfferResponseMessage.AdjustmentApproved(request.RequestedQuantity) : OfferResponseMessage.AdjustmentRejected,
            "CommitmentAdjustmentRequest", request.Id, now, ct);
        return Result.Success(new CommitmentAdjustmentResultResponse(request.Id, request.Status, request.RequestedQuantity));
    }
}
