using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Commitments.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Application.Features.OfferResponses;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.Commitments.Common;

namespace HQSCare.Application.Features.Commitments.Commands.WithdrawCommitment;

internal sealed class WithdrawCommitmentCommandHandler(CommitmentMutationGuard guard, ICommitmentMutationContext context, IChangeHistoryRepository histories,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock) : IRequestHandler<WithdrawCommitmentCommand, Result<CommitmentMutationResponse>>
{
    public async Task<Result<CommitmentMutationResponse>> Handle(WithdrawCommitmentCommand command, CancellationToken ct)
    {
        var loaded = await guard.LoadAsync(command.OrchardId, command.CommitmentId, command.RowVersion, ct, allowAwaitingOnClosed: true);
        if (loaded.IsFailure)
        {
            return Result.Failure<CommitmentMutationResponse>(loaded.Error);
        }
        var commitment = loaded.Value;
        var item = commitment.SupplyRequestItem!;
        var now = clock.GetUtcNow();
        // GBR-132 / D3: an orchard that has not delivered may leave terms it no longer accepts, even past the deadline.
        var hasActiveLots = commitment.NeedsReconfirmation(item.TermsVersion) && await guard.HasActiveLotsAsync(commitment, ct);
        var leavingChangedTerms = commitment.NeedsReconfirmation(item.TermsVersion) && !hasActiveLots;
        var blocked = await guard.CheckQuantityChangeAsync(commitment, true, ct, leavingChangedTerms);
        if (blocked.IsFailure)
        {
            return Result.Failure<CommitmentMutationResponse>(blocked.Error);
        }
        var result = commitment.Withdraw(clock.GetVietnamToday(), now, item.ResponseDeadline, item.TermsVersion,
            item.OrchardSupplyRequest?.Status == SupplyRequestStatus.Closed, hasActiveLots);
        if (result.IsFailure)
        {
            return Result.Failure<CommitmentMutationResponse>(result.Error);
        }
        await histories.AddAsync(ChangeHistory.Create("OutputCommitment", commitment.Id, "Delete", "DeletedAt",
            JsonSerializer.Serialize(new { DeletedAt = (DateTimeOffset?)null }), JsonSerializer.Serialize(new { commitment.DeletedAt }), command.Reason,
            actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        if (await context.GetPendingAdjustmentAsync(commitment.Id, ct) is { } adjustment && adjustment.Cancel(actor.Id, now).IsSuccess)
        {
            await histories.AddAsync(CommitmentAdjustmentHistory.Cancelled(adjustment, command.Reason, actor.Id, ip.ClientIp, now), ct);
        }
        await guard.NotifyIfAllocatedAsync(commitment, now,
            allocation => CommitmentChangeMessage.Withdrawn(allocation, commitment.CommittedQuantity, command.Reason), ct);
        if (leavingChangedTerms && await context.GetTrackedAllocationAsync(commitment.MemberOrchardId, commitment.SupplyRequestItemId, ct) is
            { AllocatedQuantity: > 0m } allocated)
        {
            // C1: otherwise the orchard could still deliver against terms it has just left.
            var before = JsonSerializer.Serialize(new { allocated.AllocatedQuantity, allocated.AcceptedQuantity });
            allocated.ReduceTo(0m);
            await histories.AddAsync(ChangeHistory.Create("ContractAllocation", allocated.Id, "Update", "AllocatedQuantity,AcceptedQuantity", before,
                JsonSerializer.Serialize(new { allocated.AllocatedQuantity, allocated.AcceptedQuantity }), command.Reason, actor.Id, ActorType.User,
                now, clientIp: ip.ClientIp), ct);
        }
        return Result.Success(CommitmentMutationResponse.From(commitment));
    }
}
