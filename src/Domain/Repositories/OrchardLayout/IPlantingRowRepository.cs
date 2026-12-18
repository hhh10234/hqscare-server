using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IPlantingRowRepository
{
#if NAME_KEY_DROP
    Task AddAsync(PlantingRow plantingRow, CancellationToken ct);
#endif
    Task<PlantingRow?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<bool> ExistsInZoneAsync(Guid plantingRowId, Guid zoneId, CancellationToken ct = default);
    Task<int?> GetVertexCountByIdAsync(Guid plantingRowId, Guid? zoneId = null, CancellationToken ct = default);
    Task<IReadOnlyList<PlantingRow>> GetByZoneIdAsync(Guid zoneId, CancellationToken ct = default);
    Task<bool> HasAssociatedHistoryAsync(Guid plantingRowId, CancellationToken ct = default);
    void Remove(PlantingRow plantingRow);
    void SetOriginalRowVersion(PlantingRow plantingRow, byte[] rowVersion);
}
