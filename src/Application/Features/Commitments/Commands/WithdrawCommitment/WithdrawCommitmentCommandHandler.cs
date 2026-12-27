using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Commitments.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.Commitments.Common;

namespace HQSCare.Application.Features.Commitments.Commands.WithdrawCommitment;

internal sealed class WithdrawCommitmentCommandHandler(CommitmentMutationGuard guard, IChangeHistoryRepository histories,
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
        var blocked = await guard.CheckQuantityChangeAsync(commitment, true, ct,
            commitment.NeedsReconfirmation(commitment.SupplyRequestItem!.TermsVersion));
        if (blocked.IsFailure)
        {
            return Result.Failure<CommitmentMutationResponse>(blocked.Error);
        }
        var item = commitment.SupplyRequestItem!;
        var now = clock.GetUtcNow();
        // GBR-132 / D3: an orchard that has not delivered may leave terms it no longer accepts, even past the deadline.
        var hasActiveLots = commitment.NeedsReconfirmation(item.TermsVersion) && await guard.HasActiveLotsAsync(commitment, ct);
        var result = commitment.Withdraw(clock.GetVietnamToday(), now, item.ResponseDeadline, item.TermsVersion,
            item.OrchardSupplyRequest?.Status == SupplyRequestStatus.Closed, hasActiveLots);
        if (result.IsFailure)
        {
            return Result.Failure<CommitmentMutationResponse>(result.Error);
        }
        await histories.AddAsync(ChangeHistory.Create("OutputCommitment", commitment.Id, "Delete", "DeletedAt",
            JsonSerializer.Serialize(new { DeletedAt = (DateTimeOffset?)null }), JsonSerializer.Serialize(new { commitment.DeletedAt }), command.Reason,
            actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        await guard.NotifyIfAllocatedAsync(commitment, now,
            allocation => CommitmentChangeMessage.Withdrawn(allocation, commitment.CommittedQuantity, command.Reason), ct);
        return Result.Success(CommitmentMutationResponse.From(commitment));
    }
}
