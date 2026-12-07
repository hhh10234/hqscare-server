using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IPlantRepository
{
    Task<Plant?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<Plant>> GetByIdsWithHierarchyAsync(IEnumerable<Guid> ids, CancellationToken ct = default);
    Task<Plant?> GetActiveByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default);
    Task<IReadOnlyList<Plant>> GetHistoryByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default);
    Task<Plant?> GetLatestByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default);
    Task<bool> HasPlantsOnRowAsync(Guid rowId, CancellationToken ct = default);
    Task<bool> HasActivePlantsOnRowAsync(Guid rowId, CancellationToken ct = default);
    Task<bool> HasAnyPlantByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default);
    Task<HashSet<Guid>> GetPositionIdsWithPlantsByRowIdAsync(Guid rowId, CancellationToken ct = default);
    Task AddAsync(Plant plant, CancellationToken ct = default);
    void SetOriginalRowVersion(Plant plant, byte[] rowVersion);
}
