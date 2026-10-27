using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IMemberOrchardRepository
{
    Task<MemberOrchard?> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task<MemberOrchard?> GetForUpdateAsync(
        Guid id, byte[] originalRowVersion, CancellationToken ct = default);

    Task<bool> ExistsByCodeAsync(string normalizedCode, CancellationToken ct = default);

    Task AddAsync(MemberOrchard orchard, CancellationToken ct = default);
}
