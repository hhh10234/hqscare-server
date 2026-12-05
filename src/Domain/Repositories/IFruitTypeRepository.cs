using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IFruitTypeRepository
{
#if NAME_KEY_DROP
    Task AddAsync(FruitType fruitType, CancellationToken ct);
    Task<string?> FindConflictingNameAsync(string name, Guid? excludedId, CancellationToken ct);
#endif
    Task<FruitType?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default);
}
