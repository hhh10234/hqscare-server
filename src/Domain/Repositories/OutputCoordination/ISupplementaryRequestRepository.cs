using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface ISupplementaryRequestRepository
{
    Task<SupplementaryRequest?> GetForChangeAsync(Guid contractId, Guid id, CancellationToken ct)
        => Task.FromResult<SupplementaryRequest?>(null);
    Task AddRangeAsync(IReadOnlyList<SupplementaryRequest> requests, CancellationToken ct);
}
