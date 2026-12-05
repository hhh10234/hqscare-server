using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.Commitments.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Commitments.Commands.WithdrawCommitment;

internal sealed class WithdrawCommitmentCommandHandler(CommitmentMutationGuard guard, IChangeHistoryRepository histories,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock) : IRequestHandler<WithdrawCommitmentCommand, Result<CommitmentMutationDto>>
{
    public async Task<Result<CommitmentMutationDto>> Handle(WithdrawCommitmentCommand command, CancellationToken ct)
    {
        var loaded = await guard.LoadAsync(command.OrchardId, command.CommitmentId, command.RowVersion, ct);
        if (loaded.IsFailure)
        {
            return Result.Failure<CommitmentMutationDto>(loaded.Error);
        }
        var commitment = loaded.Value;
        var now = clock.GetUtcNow();
        var result = commitment.Withdraw(clock.GetVietnamToday(), now, commitment.SupplyRequestItem!.ResponseDeadline);
        if (result.IsFailure)
        {
            return Result.Failure<CommitmentMutationDto>(result.Error);
        }
        await histories.AddAsync(ChangeHistory.Create("OutputCommitment", commitment.Id, "Delete", "DeletedAt",
            JsonSerializer.Serialize(new { DeletedAt = (DateTimeOffset?)null }), JsonSerializer.Serialize(new { commitment.DeletedAt }), command.Reason,
            actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        await guard.NotifyIfAllocatedAsync(commitment, now,
            allocation => CommitmentChangeMessage.Withdrawn(allocation, commitment.CommittedQuantity, command.Reason), ct);
        return Result.Success(new CommitmentMutationDto(commitment.Id, commitment.SupplyRequestItemId, commitment.CommittedQuantity,
            commitment.DeletedAt, () => commitment.RowVersion));
    }
}
