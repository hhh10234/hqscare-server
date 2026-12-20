using HQSCare.Application.Common.Models;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.MaterialConsumption.Contracts;

public sealed record MaterialConsumptionReportResponse(
    Guid? CropSeasonId,
    Guid? ZoneId,
    Guid? InventoryItemId,
    DateOnly? FromDate,
    DateOnly? ToDate,
    bool HasConsumption,
    int ItemCount,
    int TaskCount,
    decimal TotalEstimatedCost,
    bool HasUnknownCostBasis,
    PaginatedList<MaterialConsumptionRowResponse> Rows);

public sealed record MaterialConsumptionRowResponse(
    Guid InventoryItemId,
    string ItemName,
    InventoryItemStatus ItemStatus,
    Guid? InputProductId,
    Guid StockUnitId,
    string StockUnitCode,
    string StockUnitName,
    decimal QuantityUsed,
    int TaskCount,
    decimal EstimatedCost,
    bool HasUnknownCostBasis,
    decimal UnknownCostQuantity);
