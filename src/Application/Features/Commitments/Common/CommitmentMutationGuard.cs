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
    // allowAwaitingOnClosed: reconfirm and withdraw still reach a commitment awaiting reconfirmation on a Closed request
    // (AMENDMENT-v0.6 §2, F4); the domain method then applies the quantity and delivery-lot rules.
    public async Task<Result<OutputCommitment>> LoadAsync(Guid orchardId, Guid id, byte[] token, CancellationToken ct,
        bool allowAwaitingOnClosed = false, bool allowClosedRequest = false)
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
        // B2 (AMENDMENT-v0.9 §8): an accepted allocation outlives the request, so asking to lower it stays possible (UC-094).
        if (!allowClosedRequest && commitment.SupplyRequestItem?.OrchardSupplyRequest?.Status == SupplyRequestStatus.Closed &&
            !(allowAwaitingOnClosed && commitment.NeedsReconfirmation(commitment.SupplyRequestItem.TermsVersion)))
        {
            return Result.Failure<OutputCommitment>(OutputCommitmentErrors.SupplyRequestClosed);
        }
        if (!commitment.RowVersion.SequenceEqual(token))
        {
            return Result.Failure<OutputCommitment>(CommonErrors.ConcurrencyConflict);
        }
        return Result.Success(commitment);
    }

    // AMENDMENT-v0.8 B1/B4: after registration closes the quantity is fixed; once the orchard accepted an allocation it asks
    // for an adjustment instead of revising or withdrawing.
    public async Task<Result> CheckQuantityChangeAsync(OutputCommitment commitment, bool quantityChanges, CancellationToken ct,
        bool leavingChangedTerms = false)
    {
        if (!quantityChanges)
        {
            return Result.Success();
        }
        // GBR-132, C1 (AMENDMENT-v0.9 §8): an orchard may leave terms it no longer accepts, even with an accepted allocation or after
        // registration closed; the withdrawal then sets that allocation to zero.
        if (leavingChangedTerms)
        {
            return Result.Success();
        }
        var allocation = await context.GetAllocationAsync(commitment.MemberOrchardId, commitment.SupplyRequestItemId, ct);
        if (allocation is { AcceptedQuantity: > 0m })
        {
            return Result.Failure(OfferResponseErrors.CommitmentAllocationAccepted);
        }
        return commitment.SupplyRequestItem?.OrchardSupplyRequest?.RegistrationClosed == true
            ? Result.Failure(OfferResponseErrors.CommitmentRegistrationClosed)
            : Result.Success();
    }

    // MSG-132 (AMENDMENT-v0.9 §6, D12): warns once when the undelivered commitments go above what is left of the expected yield.
    // Orchards without an expected yield, and items not measured in a mass unit, are never asked.
    public async Task<Result> CheckExpectedYieldAsync(Guid orchardId, Guid supplyRequestItemId, decimal quantity, Guid? commitmentId, bool confirmed,
        CancellationToken ct) =>
        !confirmed && await context.ExceedsExpectedYieldAsync(orchardId, supplyRequestItemId, quantity, commitmentId, ct)
            ? Result.Failure(OutputCommitmentErrors.AboveExpectedYield)
            : Result.Success();

    public Task<bool> HasActiveLotsAsync(OutputCommitment commitment, CancellationToken ct) =>
        context.HasActiveLotsAsync(commitment.MemberOrchardId, commitment.SupplyRequestItemId, ct);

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
