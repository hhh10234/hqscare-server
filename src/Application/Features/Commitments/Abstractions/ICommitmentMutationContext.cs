using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Commitments;

public interface ICommitmentMutationContext
{
    Guid? LockedContractId { get; }
    void PinLockedContract(Guid contractId);
    Task<Result<Guid>> ResolveContractAsync(Guid orchardId, IReadOnlyList<Guid> itemIds, Guid actorId, CancellationToken ct);
    Task<Guid?> ResolveSupplyItemAsync(Guid orchardId, Guid commitmentId, Guid actorId, CancellationToken ct);
    Task<IReadOnlyList<SupplyRequestItem>> LoadItemsAsync(IReadOnlyList<Guid> ids, CancellationToken ct);

    // GBR-132: whether the orchard has a non-cancelled delivery lot for the supply request item.
    Task<bool> HasActiveLotsAsync(Guid orchardId, Guid supplyRequestItemId, CancellationToken ct);

    // GBR-127 / MSG-84: allocation of the orchard on the supply request item, or null when none is recorded.
    Task<CommitmentAllocationInfo?> GetAllocationAsync(Guid orchardId, Guid supplyRequestItemId, CancellationToken ct);

    // C1: tracked allocation of the orchard on the supply request item.
    Task<ContractAllocation?> GetTrackedAllocationAsync(Guid orchardId, Guid supplyRequestItemId, CancellationToken ct);

    // Stages a CommitmentChanged outbox job for cooperative representatives in the contract transaction.
    Task StageCommitmentChangedAsync(Guid commitmentId, Guid actorId, DateTimeOffset occurredAt, string message, CancellationToken ct);
}

public sealed record CommitmentAllocationInfo(string OrchardName, decimal AllocatedQuantity, decimal AcceptedQuantity = 0m);
