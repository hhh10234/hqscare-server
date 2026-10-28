using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IMemberOrchardRepository
{
    Task<MemberOrchard?> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task<MemberOrchard?> GetForUpdateAsync(
        Guid id, byte[] originalRowVersion, CancellationToken ct = default);

    Task<MemberOrchard?> GetByCodeAsync(string normalizedCode, CancellationToken ct = default);

    Task<MemberOrchard?> GetByNameAsync(
        string name, Guid? excludedId = null, CancellationToken ct = default);

    Task AddAsync(MemberOrchard orchard, CancellationToken ct = default);
}
