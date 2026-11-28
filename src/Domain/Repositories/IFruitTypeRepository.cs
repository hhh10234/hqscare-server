using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IFruitTypeRepository
{
    Task<FruitType?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default);
}
