using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IVarietyRepository
{
#if NAME_KEY_DROP
    Task AddAsync(Variety variety, CancellationToken ct);
    Task<string?> FindConflictingNameAsync(Guid fruitTypeId, string name, Guid? excludedId, CancellationToken ct);
#endif
    Task<Variety?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default);
}
