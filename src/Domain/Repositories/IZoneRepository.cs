using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IZoneRepository
{
    Task<Zone?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<Zone>> GetByMemberOrchardIdAsync(Guid memberOrchardId, CancellationToken ct = default);
    Task AddAsync(Zone zone, CancellationToken ct = default);
}
