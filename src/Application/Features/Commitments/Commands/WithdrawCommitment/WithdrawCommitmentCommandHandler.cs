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
        var loaded = await guard.LoadAsync(command.OrchardId, command.CommitmentId, command.RowVersion, ct);
        if (loaded.IsFailure)
        {
            return Result.Failure<CommitmentMutationResponse>(loaded.Error);
        }
        var commitment = loaded.Value;
        var now = clock.GetUtcNow();
        var result = commitment.Withdraw(clock.GetVietnamToday(), now, commitment.SupplyRequestItem!.ResponseDeadline);
        if (result.IsFailure)
        {
            return Result.Failure<CommitmentMutationResponse>(result.Error);
        }
        await histories.AddAsync(ChangeHistory.Create("OutputCommitment", commitment.Id, "Delete", "DeletedAt",
            JsonSerializer.Serialize(new { DeletedAt = (DateTimeOffset?)null }), JsonSerializer.Serialize(new { commitment.DeletedAt }), command.Reason,
            actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        await guard.NotifyIfAllocatedAsync(commitment, now,
            allocation => CommitmentChangeMessage.Withdrawn(allocation, commitment.CommittedQuantity, command.Reason), ct);
        return Result.Success(new CommitmentMutationResponse(commitment.Id, commitment.SupplyRequestItemId, commitment.CommittedQuantity,
            commitment.DeletedAt, () => commitment.RowVersion));
    }
}
