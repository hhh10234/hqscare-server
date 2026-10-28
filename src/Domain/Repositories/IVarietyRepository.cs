using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IVarietyRepository
{
    Task<Variety?> GetByCodeAsync(Guid fruitTypeId, string code, CancellationToken ct = default);
    Task<Variety?> GetByNameAsync(
        Guid fruitTypeId, string name, Guid? excludedId = null, CancellationToken ct = default);
    Task<Variety?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default);
    Task AddAsync(Variety variety, CancellationToken ct = default);
}
