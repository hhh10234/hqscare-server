using HQSCare.Domain.Entities;
using NetTopologySuite.Geometries;

namespace HQSCare.Domain.Repositories;

public interface IMemberOrchardRepository
{
#if NAME_KEY_DROP
    Task AddAsync(MemberOrchard orchard, CancellationToken ct);
#endif
    Task<MemberOrchard?> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task<MemberOrchard?> GetByIdAsNoTrackingAsync(Guid id, CancellationToken ct = default) => GetByIdAsync(id, ct);

    Task<MemberOrchard?> GetForUpdateAsync(
        Guid id, byte[] originalRowVersion, CancellationToken ct = default);

    void SetOriginalRowVersion(MemberOrchard orchard, byte[] rowVersion);

    Task<bool> HasConflictingBoundaryAsync(
        Guid excludedOrchardId, Polygon candidateBoundary, CancellationToken ct = default);

    Task<MemberOrchard?> GetByPlantIdAsync(Guid plantId, CancellationToken ct = default);

    Task<MemberOrchard?> GetByPlantPositionIdAsync(Guid plantPositionId, CancellationToken ct = default);

    Task<MemberOrchard?> GetByOwnerIdAsync(Guid ownerId, CancellationToken ct = default);

    Task<IReadOnlyList<MemberOrchard>> GetByIdsAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<MemberOrchard>>([]);

    Task<IReadOnlyList<MemberOrchard>> GetActiveOrchardsAsync(CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<MemberOrchard>>([]);

    Task<IReadOnlyList<MemberOrchard>> GetActiveOrchardsByVarietyAsync(Guid varietyId, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<MemberOrchard>>([]);
}
