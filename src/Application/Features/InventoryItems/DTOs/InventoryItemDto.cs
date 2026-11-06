using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InventoryItems.DTOs;

public sealed record InventoryItemDto(
    Guid Id,
    Guid OrchardId,
    InventoryItemType ItemType,
    string ItemName,
    Guid StockUnitId,
    string StockUnitName,
    Guid? InputProductId,
    string? InputProductName,
    string? PurchasePackage,
    decimal ConversionFactor,
    decimal OnHandQuantity,
    decimal ReservedQuantity,
    decimal AvailableQuantity,
    decimal DamagedQuantity,
    decimal LostQuantity,
    decimal RetiredQuantity,
    decimal? WeightedAverageCost,
    InventoryItemStatus Status,
    byte[] RowVersion);
