using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IContractAllocationRepository
{
    Task<IReadOnlyList<ContractAllocation>> GetForContractAsync(Guid contractId, CancellationToken ct);
    Task AddRangeAsync(IReadOnlyList<ContractAllocation> allocations, CancellationToken ct);
    Task<IReadOnlyDictionary<Guid, Guid>> GetOwnersAsync(IReadOnlyList<Guid> orchardIds, CancellationToken ct);
}
