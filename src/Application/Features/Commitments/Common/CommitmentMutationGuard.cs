using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;


namespace HQSCare.Application.Features.Commitments.Common;

internal sealed class CommitmentMutationGuard(ICommitmentMutationContext context, IOutputCommitmentRepository commitments,
    IOutputContractRepository contracts, ICurrentUser actor)
{
    public async Task<Result<OutputCommitment>> LoadAsync(Guid orchardId, Guid id, byte[] token, CancellationToken ct)
    {
        var itemId = await context.ResolveSupplyItemAsync(orchardId, id, actor.Id, ct);
        if (itemId is null)
        {
            return Result.Failure<OutputCommitment>(OutputCommitmentErrors.NotFound(id));
        }
        var parent = await context.ResolveContractAsync(orchardId, [itemId.Value], actor.Id, ct);
        if (parent.IsFailure)
        {
            return Result.Failure<OutputCommitment>(parent.Error);
        }
        if (context.LockedContractId != parent.Value)
        {
            return Result.Failure<OutputCommitment>(CommonErrors.ConcurrencyConflict);
        }
        var contract = await contracts.GetByIdAsync(parent.Value, ct);
        if (contract is null)
        {
            return Result.Failure<OutputCommitment>(OutputCommitmentErrors.NotFound(id));
        }
        if (contract.Status != OutputContractStatus.Open)
        {
            return Result.Failure<OutputCommitment>(OutputContract.NotOpenError(contract.Status));
        }
        var commitment = await commitments.GetByIdAsync(orchardId, id, ct);
        if (commitment is null)
        {
            return Result.Failure<OutputCommitment>(OutputCommitmentErrors.NotFound(id));
        }
        if (commitment.SupplyRequestItem?.OrchardSupplyRequest?.Status == SupplyRequestStatus.Closed)
        {
            return Result.Failure<OutputCommitment>(OutputCommitmentErrors.SupplyRequestClosed);
        }
        if (!commitment.RowVersion.SequenceEqual(token))
        {
            return Result.Failure<OutputCommitment>(CommonErrors.ConcurrencyConflict);
        }
        return Result.Success(commitment);
    }

    // MSG-84: the cooperative is told only when the orchard already holds an allocation (> 0); the allocation itself is not changed.
    public async Task NotifyIfAllocatedAsync(OutputCommitment commitment, DateTimeOffset occurredAt,
        Func<CommitmentAllocationInfo, string> message, CancellationToken ct)
    {
        var allocation = await context.GetAllocationAsync(commitment.MemberOrchardId, commitment.SupplyRequestItemId, ct);
        if (allocation is { AllocatedQuantity: > 0m })
        {
            await context.StageCommitmentChangedAsync(commitment.Id, actor.Id, occurredAt, message(allocation), ct);
        }
    }
}
