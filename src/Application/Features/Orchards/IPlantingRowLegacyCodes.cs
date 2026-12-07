#if !NAME_KEY_DROP
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.Orchards;

public interface IPlantingRowLegacyCodes
{
    Task<bool> ExistsByCodeAsync(Guid zoneId, string normalizedCode, CancellationToken ct);
    Task AddAsync(PlantingRow plantingRow, string code, bool codeWasSupplied, CancellationToken ct);
    string GetTrackedCode(PlantingRow plantingRow);
    Task<bool> ArchiveSoftDeletedCodeAsync(PlantingRow plantingRow, byte[] expectedRowVersion, CancellationToken ct);
}
#endif
