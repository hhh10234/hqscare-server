using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IOrchardLayoutVersionRepository
{
    Task<OrchardLayoutVersion?> GetByIdAsync(Guid orchardId, Guid versionId, CancellationToken ct = default);
    Task<int> GetNextVersionNumberAsync(Guid orchardId, CancellationToken ct = default);
    Task<int> CountManualVersionsAsync(Guid orchardId, CancellationToken ct = default);
    Task AddAsync(OrchardLayoutVersion version, CancellationToken ct = default);
    void Remove(OrchardLayoutVersion version);
}
