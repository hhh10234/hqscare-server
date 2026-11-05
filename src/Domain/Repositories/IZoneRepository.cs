using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IZoneRepository
{
    Task<Zone?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<Zone?> GetByIdWithoutRowsAsync(Guid id, CancellationToken ct = default);
    Task<int?> GetVertexCountByIdAsync(Guid zoneId, Guid? memberOrchardId = null, CancellationToken ct = default);
    Task<IReadOnlyList<Zone>> GetByMemberOrchardIdAsync(Guid memberOrchardId, CancellationToken ct = default);
    Task<bool> ExistsByCodeAsync(Guid memberOrchardId, string normalizedCode, CancellationToken ct = default);
    Task<bool> HasAssociatedHistoryAsync(Guid zoneId, CancellationToken ct = default);
    Task AddAsync(Zone zone, CancellationToken ct = default);
    void Remove(Zone zone);
    void SetOriginalRowVersion(Zone zone, byte[] rowVersion);
}
