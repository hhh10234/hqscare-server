using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InventoryItems.Contracts;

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

public sealed record RecordMaterialStockReceiptRequest(
    DateTimeOffset? ReceivedAt,
    decimal? PackageQuantity,
    decimal? PackagePrice,
    MovementSourceType? SourceType,
    string? Note,
    byte[] RowVersion,
    Guid? PackageUnitId = null,
    decimal? QuantityPerPackage = null);

public sealed record RecordStockAdjustmentRequest(
    decimal? PhysicalQuantity,
    StockAdjustmentReason? Reason,
    string? Note,
    byte[] RowVersion);

public sealed record RecordToolPurchaseRequest(
    DateTimeOffset? PurchasedAt,
    int? Quantity,
    decimal? Amount,
    string? Note,
    byte[] RowVersion);

public sealed record RecordToolStatusChangeRequest(
    int? Quantity,
    ToolStatusTransitionPool? FromStatus,
    ToolStatusTransitionPool? ToStatus,
    string? Note,
    byte[] RowVersion);
