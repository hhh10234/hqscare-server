using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IUnitRepository
{
    Task<Unit?> GetByCodeAsync(string code, CancellationToken ct = default);
    Task<Unit?> GetByNameAsync(string name, Guid? excludedId = null, CancellationToken ct = default);
    Task<Unit?> GetForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default);
    Task AddAsync(Unit unit, CancellationToken ct = default);
}
