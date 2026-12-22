using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InventoryItems.Contracts;

public sealed record CreateInventoryItemResponse(Guid Id);

public sealed record InventoryItemResponse(
    Guid Id,
    Guid OrchardId,
    InventoryItemType ItemType,
    string ItemName,
    Guid StockUnitId,
    string StockUnitName,
    Guid? InputProductId,
    string? InputProductName,
    string? PurchasePackage,
    Guid? PurchasePackageUnitId,
    string? PurchasePackageUnitName,
    decimal ConversionFactor,
    bool ConversionFactorLocked,
    decimal OnHandQuantity,
    decimal ReservedQuantity,
    decimal AvailableQuantity,
    decimal DamagedQuantity,
    decimal LostQuantity,
    decimal RetiredQuantity,
    decimal? WeightedAverageCost,
    InventoryItemStatus Status,
    byte[] RowVersion);

public sealed record InventoryMovementResponse(
    Guid Id,
    MovementType MovementType,
    DateTimeOffset MovementDate,
    decimal Quantity,
    decimal? PackageQuantity,
    Guid? PackageUnitId,
    string? PackageUnitName,
    decimal? QuantityPerPackage,
    decimal? UnitPrice,
    decimal? Amount,
    MovementSourceType SourceType,
    Guid? SourceReferenceId,
    ToolStatus? FromToolStatus,
    ToolStatus? ToToolStatus,
    string? Reason,
    string? Note);

public sealed record LocalInventoryItemResponse
{
    private readonly Func<string>? _rowVersionProvider;
    private readonly string _rowVersion = string.Empty;

    public Guid Id { get; init; }
    public Guid MemberOrchardId { get; init; }
    public InventoryItemType ItemType { get; init; }
    public string ItemName { get; init; } = string.Empty;
    public Guid StockUnitId { get; init; }
    public string StockUnitCode { get; init; } = string.Empty;
    public string StockUnitName { get; init; } = string.Empty;
    public decimal ConversionFactor { get; init; }
    public string? PurchasePackage { get; init; }
    public Guid? PurchasePackageUnitId { get; init; }
    public decimal OnHandQuantity { get; init; }
    public decimal ReservedQuantity { get; init; }
    public decimal AvailableQuantity { get; init; }
    public decimal MaterialAvailableQuantity { get; init; }
    public InventoryItemStatus Status { get; init; }
    public string RowVersion
    {
        get => _rowVersionProvider != null ? _rowVersionProvider() : _rowVersion;
        init => _rowVersion = value;
    }

    public LocalInventoryItemResponse()
    {
    }

    public LocalInventoryItemResponse(
        Guid id,
        Guid memberOrchardId,
        InventoryItemType itemType,
        string itemName,
        Guid stockUnitId,
        string stockUnitCode,
        string stockUnitName,
        decimal conversionFactor,
        string? purchasePackage,
        Guid? purchasePackageUnitId,
        decimal onHandQuantity,
        decimal reservedQuantity,
        decimal availableQuantity,
        decimal materialAvailableQuantity,
        InventoryItemStatus status,
        string rowVersion)
    {
        Id = id;
        MemberOrchardId = memberOrchardId;
        ItemType = itemType;
        ItemName = itemName;
        StockUnitId = stockUnitId;
        StockUnitCode = stockUnitCode;
        StockUnitName = stockUnitName;
        ConversionFactor = conversionFactor;
        PurchasePackage = purchasePackage;
        PurchasePackageUnitId = purchasePackageUnitId;
        OnHandQuantity = onHandQuantity;
        ReservedQuantity = reservedQuantity;
        AvailableQuantity = availableQuantity;
        MaterialAvailableQuantity = materialAvailableQuantity;
        Status = status;
        _rowVersion = rowVersion;
    }

    public LocalInventoryItemResponse(
        Guid id,
        Guid memberOrchardId,
        InventoryItemType itemType,
        string itemName,
        Guid stockUnitId,
        string stockUnitCode,
        string stockUnitName,
        decimal conversionFactor,
        string? purchasePackage,
        Guid? purchasePackageUnitId,
        decimal onHandQuantity,
        decimal reservedQuantity,
        decimal availableQuantity,
        decimal materialAvailableQuantity,
        InventoryItemStatus status,
        Func<string> rowVersionProvider)
    {
        Id = id;
        MemberOrchardId = memberOrchardId;
        ItemType = itemType;
        ItemName = itemName;
        StockUnitId = stockUnitId;
        StockUnitCode = stockUnitCode;
        StockUnitName = stockUnitName;
        ConversionFactor = conversionFactor;
        PurchasePackage = purchasePackage;
        PurchasePackageUnitId = purchasePackageUnitId;
        OnHandQuantity = onHandQuantity;
        ReservedQuantity = reservedQuantity;
        AvailableQuantity = availableQuantity;
        MaterialAvailableQuantity = materialAvailableQuantity;
        Status = status;
        _rowVersionProvider = rowVersionProvider;
    }
}
