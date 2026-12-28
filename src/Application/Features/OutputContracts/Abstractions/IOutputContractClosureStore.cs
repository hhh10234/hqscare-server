using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.OutputContracts;

// Side effects of ending an output contract (AMENDMENT-v0.5 §1), executed inside the contract transaction.
public interface IOutputContractClosureStore
{
    // Tracked open supplementary requests of every item of the contract.
    Task<IReadOnlyList<SupplementaryRequest>> GetOpenSupplementaryRequestsAsync(Guid contractId, CancellationToken ct);

    // Tracked commitment adjustment requests of the contract that still wait for the cooperative's decision.
    Task<IReadOnlyList<CommitmentAdjustmentRequest>> GetPendingAdjustmentsAsync(Guid contractId, CancellationToken ct);

    // Snapshots the orchard owners with commitments, allocations or supplementary requests on the contract (MSG-94).
    Task StageContractEndedRecipientsAsync(Guid contractId, Guid actorId, DateTimeOffset occurredAt, CancellationToken ct);
}
