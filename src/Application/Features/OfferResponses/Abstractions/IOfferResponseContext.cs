using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OfferResponses;

public sealed record OfferContext<T>(T Entity, OutputContractStatus ContractStatus, string OrchardName);

public sealed record AdjustmentContext(CommitmentAdjustmentRequest Request, OutputCommitment Commitment, ContractAllocation? Allocation,
    OutputContractStatus ContractStatus, Guid? OwnerId, decimal Delivered);

public interface IOfferResponseContext
{
    Task<Guid?> ResolveContractAsync(OfferTarget target, Guid id, CancellationToken ct);

    // The owner's own record; null when it does not exist or the orchard is not theirs (fail-closed 404).
    Task<OfferContext<ContractAllocation>?> GetOwnAllocationAsync(Guid orchardId, Guid id, Guid ownerId, CancellationToken ct);
    Task<OfferContext<SupplementaryRequest>?> GetOwnSupplementaryAsync(Guid orchardId, Guid id, Guid ownerId, CancellationToken ct);

    Task<ContractAllocation?> GetAllocationForCommitmentAsync(OutputCommitment commitment, CancellationToken ct);

    // GBR-127: ordinary lots only; declared until weighed, weighed until inspected, then accepted; cancelled count nothing.
    Task<decimal> GetCountedDeliveredAsync(Guid orchardId, Guid supplyRequestItemId, CancellationToken ct);

    Task<bool> HasPendingAdjustmentAsync(Guid commitmentId, CancellationToken ct);
    Task AddAdjustmentAsync(CommitmentAdjustmentRequest request, CancellationToken ct);
    Task<AdjustmentContext?> GetAdjustmentAsync(Guid id, CancellationToken ct);

    Task<IReadOnlyList<OrchardAllocationResponse>?> ListOrchardAllocationsAsync(Guid orchardId, Guid ownerId, OfferResponseStatus? status,
        CancellationToken ct);
    Task<IReadOnlyList<ContractAllocationResponse>?> ListContractAllocationsAsync(Guid contractId, DateOnly today, CancellationToken ct);
    Task<IReadOnlyList<CommitmentAdjustmentResponse>?> ListContractAdjustmentsAsync(Guid contractId, CancellationToken ct);
}
