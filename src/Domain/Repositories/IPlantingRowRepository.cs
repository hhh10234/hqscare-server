using HQSCare.Domain.Entities;

namespace HQSCare.Domain.Repositories;

public interface IPlantingRowRepository
{
    Task<PlantingRow?> GetByIdAsync(Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<PlantingRow>> GetByZoneIdAsync(Guid zoneId, CancellationToken ct = default);
    Task<bool> ExistsByCodeAsync(Guid zoneId, string normalizedCode, CancellationToken ct = default);
    Task<bool> HasAssociatedHistoryAsync(Guid plantingRowId, CancellationToken ct = default);
    Task AddAsync(PlantingRow plantingRow, CancellationToken ct = default);
    void Remove(PlantingRow plantingRow);
    void SetOriginalRowVersion(PlantingRow plantingRow, byte[] rowVersion);
}
