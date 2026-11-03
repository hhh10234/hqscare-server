using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IFruitTypeRepository
{
    Task<FruitType?> GetByCodeAsync(string code, CancellationToken ct = default);
    Task<FruitType?> GetByNameAsync(string name, Guid? excludedId = null, CancellationToken ct = default);
    Task<FruitType?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default);
    Task AddAsync(FruitType fruitType, CancellationToken ct = default);
}
