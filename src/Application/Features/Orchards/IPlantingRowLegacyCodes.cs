using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Orchards;

public interface IPlantingRowLegacyCodes
{
    Task<bool> ExistsByCodeAsync(Guid zoneId, string normalizedCode, CancellationToken ct);
    Task AddAsync(PlantingRow plantingRow, string code, CancellationToken ct);
    string GetTrackedCode(PlantingRow plantingRow);
}
