using HQSCare.Application.Features.MaterialConsumption.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.MaterialConsumption;

public interface IMaterialConsumptionQueries
{
    /// <summary>True when the crop season exists and its zone belongs to the orchard.</summary>
    Task<bool> CropSeasonBelongsToOrchardAsync(Guid orchardId, Guid cropSeasonId, CancellationToken ct = default);

    /// <summary>Type of the inventory item, or null when it does not exist or belongs to another orchard.</summary>
    Task<InventoryItemType?> GetInventoryItemTypeAsync(Guid orchardId, Guid inventoryItemId, CancellationToken ct = default);

    Task<MaterialConsumptionReportResponse> GetReportAsync(
        Guid orchardId,
        Guid? cropSeasonId,
        Guid? zoneId,
        Guid? inventoryItemId,
        DateOnly? fromDate,
        DateOnly? toDate,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);
}
