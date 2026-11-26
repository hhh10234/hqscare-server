using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface ISupplementaryRequestRepository
{
    Task AddRangeAsync(IReadOnlyList<SupplementaryRequest> requests, CancellationToken ct);
}
