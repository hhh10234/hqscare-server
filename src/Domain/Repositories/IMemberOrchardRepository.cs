using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IMemberOrchardRepository
{
    Task<MemberOrchard?> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task<MemberOrchard?> GetByIdAsNoTrackingAsync(Guid id, CancellationToken ct = default) => GetByIdAsync(id, ct);

    Task<MemberOrchard?> GetForUpdateAsync(
        Guid id, byte[] originalRowVersion, CancellationToken ct = default);

    Task<MemberOrchard?> GetByCodeAsync(string normalizedCode, CancellationToken ct = default);

    Task AddAsync(MemberOrchard orchard, CancellationToken ct = default);

    void SetOriginalRowVersion(MemberOrchard orchard, byte[] rowVersion);

    Task<MemberOrchard?> GetByPlantIdAsync(Guid plantId, CancellationToken ct = default);

    Task<MemberOrchard?> GetByPlantPositionIdAsync(Guid plantPositionId, CancellationToken ct = default);

    Task<MemberOrchard?> GetByOwnerIdAsync(Guid ownerId, CancellationToken ct = default);
}
