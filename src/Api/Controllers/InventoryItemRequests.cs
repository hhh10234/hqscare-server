using HQSCare.Domain.Enums;

namespace HQSCare.Api.Controllers;

public sealed record CreateInventoryItemRequest(
    InventoryItemType? ItemType,
    string ItemName,
    Guid StockUnitId,
    Guid? InputProductId,
    Guid? PurchasePackageUnitId,
    decimal? ConversionFactor);

public sealed record UpdateInventoryItemRequest(
    string ItemName,
    Guid StockUnitId,
    Guid? InputProductId,
    Guid? PurchasePackageUnitId,
    decimal? ConversionFactor,
    byte[] RowVersion);

public sealed record UpdateInventoryItemStatusRequest(bool? IsActive, byte[] RowVersion);

public sealed record CreateLocalMaterialRequest(
    string ItemName,
    Guid StockUnitId,
    decimal? ConversionFactor = 1.0m,
    Guid? PurchasePackageUnitId = null);

public sealed record CreateLocalToolRequest(
    string ItemName,
    Guid StockUnitId);
