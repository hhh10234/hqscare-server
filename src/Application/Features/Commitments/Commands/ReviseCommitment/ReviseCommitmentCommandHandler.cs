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

namespace HQSCare.Application.Features.Commitments.Commands.ReviseCommitment;

internal sealed class ReviseCommitmentCommandHandler(CommitmentMutationGuard guard, IChangeHistoryRepository histories,
    ICurrentUser actor, IClientIpProvider ip, TimeProvider clock) : IRequestHandler<ReviseCommitmentCommand, Result<CommitmentMutationResponse>>
{
    public async Task<Result<CommitmentMutationResponse>> Handle(ReviseCommitmentCommand command, CancellationToken ct)
    {
        var loaded = await guard.LoadAsync(command.OrchardId, command.CommitmentId, command.RowVersion, ct);
        if (loaded.IsFailure)
        {
            return Result.Failure<CommitmentMutationResponse>(loaded.Error);
        }
        var commitment = loaded.Value;
        var previousQuantity = commitment.CommittedQuantity;
        var previous = JsonSerializer.Serialize(new { commitment.CommittedQuantity, commitment.Notes });
        var now = clock.GetUtcNow();
        var result = commitment.Revise(command.Quantity!.Value, clock.GetVietnamToday(), now, commitment.SupplyRequestItem!.ResponseDeadline, command.Notes);
        if (result.IsFailure)
        {
            return Result.Failure<CommitmentMutationResponse>(result.Error);
        }
        await histories.AddAsync(ChangeHistory.Create("OutputCommitment", commitment.Id, "Update", "CommittedQuantity,Notes,CommitmentDate,CommittedAt",
            previous, JsonSerializer.Serialize(new { commitment.CommittedQuantity, commitment.Notes }), command.Reason,
            actor.Id, ActorType.User, now, clientIp: ip.ClientIp), ct);
        if (commitment.CommittedQuantity != previousQuantity)
        {
            await guard.NotifyIfAllocatedAsync(commitment, now,
                allocation => CommitmentChangeMessage.Revised(allocation, previousQuantity, commitment.CommittedQuantity, command.Reason), ct);
        }
        return Result.Success(new CommitmentMutationResponse(commitment.Id, commitment.SupplyRequestItemId, commitment.CommittedQuantity,
            commitment.DeletedAt, () => commitment.RowVersion));
    }
}
