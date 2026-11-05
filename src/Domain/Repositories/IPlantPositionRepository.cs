using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IPlantPositionRepository
{
    Task<PlantPosition?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<PlantPosition>> GetByRowIdAsync(Guid rowId, CancellationToken ct = default);
    Task<int> GetCountByRowIdAsync(Guid rowId, CancellationToken ct = default);
    Task<int> GetMaxPositionCodeByRowIdAsync(Guid rowId, CancellationToken ct = default);
    Task AddAsync(PlantPosition plantPosition, CancellationToken ct = default);
    Task AddRangeAsync(IEnumerable<PlantPosition> plantPositions, CancellationToken ct = default);
    void SetOriginalRowVersion(PlantPosition plantPosition, byte[] rowVersion);
}
