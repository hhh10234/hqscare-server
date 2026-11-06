using HQSCare.Domain.Enums;

namespace HQSCare.Api.Controllers;

public sealed record CreateInventoryItemRequest(
    InventoryItemType? ItemType,
    string ItemName,
    Guid StockUnitId,
    Guid? InputProductId,
    string? PurchasePackage,
    decimal? ConversionFactor);

public sealed record UpdateInventoryItemRequest(
    string ItemName,
    Guid StockUnitId,
    Guid? InputProductId,
    string? PurchasePackage,
    decimal? ConversionFactor,
    byte[] RowVersion);

public sealed record UpdateInventoryItemStatusRequest(bool? IsActive, byte[] RowVersion);
