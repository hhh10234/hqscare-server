using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

public sealed partial class InventoryMovement : BaseEntity
{
    private InventoryMovement()
    {
    }

    private InventoryMovement(
        Guid id,
        Guid inventoryItemId,
        MovementType movementType,
        DateTimeOffset movementDate,
        decimal quantity,
        decimal? packageQuantity,
        decimal? unitPrice,
        decimal? amount,
        MovementSourceType sourceType,
        Guid? sourceReferenceId,
        ToolStatus? fromToolStatus,
        ToolStatus? toToolStatus,
        string? reason,
        string? note,
        decimal? quantityPerPackage = null,
        Guid? packageUnitId = null)
        : base(id)
    {
        InventoryItemId = inventoryItemId;
        MovementType = movementType;
        MovementDate = movementDate;
        Quantity = quantity;
        PackageQuantity = packageQuantity;
        PackageUnitId = packageUnitId;
        QuantityPerPackage = quantityPerPackage;
        UnitPrice = unitPrice;
        Amount = amount;
        SourceType = sourceType;
        SourceReferenceId = sourceReferenceId;
        FromToolStatus = fromToolStatus;
        ToToolStatus = toToolStatus;
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
    }

    public Guid InventoryItemId { get; private set; }

    public MovementType MovementType { get; private set; }

    public DateTimeOffset MovementDate { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal? PackageQuantity { get; private set; }

    public Guid? PackageUnitId { get; private set; }

    public decimal? QuantityPerPackage { get; private set; }

    public decimal? UnitPrice { get; private set; }

    public decimal? Amount { get; private set; }

    public MovementSourceType SourceType { get; private set; }

    public Guid? SourceReferenceId { get; private set; }

    public ToolStatus? FromToolStatus { get; private set; }

    public ToolStatus? ToToolStatus { get; private set; }

    public string? Reason { get; private set; }

    public string? Note { get; private set; }

    public InventoryItem? InventoryItem { get; private set; }

    public Unit? PackageUnit { get; private set; }

    internal static InventoryMovement CreateReceiptCorrection(InventoryMovement receipt, DateTimeOffset utcNow,
        decimal unitPrice, decimal amount, string reason) =>
        new(Guid.NewGuid(), receipt.InventoryItemId, MovementType.ReceiptCorrection, utcNow, 0m,
            receipt.PackageQuantity, unitPrice, amount, MovementSourceType.StockCorrection,
            receipt.Id, null, null, reason, null, receipt.QuantityPerPackage, receipt.PackageUnitId);

    internal static InventoryMovement CreateReceipt(
        Guid inventoryItemId,
        DateTimeOffset movementDate,
        decimal stockQuantity,
        decimal packageQuantity,
        decimal unitPriceInStockUnit,
        decimal amount,
        MovementSourceType sourceType = MovementSourceType.PrivatePurchase,
        Guid? sourceReferenceId = null,
        string? note = null,
        decimal? quantityPerPackage = null,
        Guid? packageUnitId = null)
    {
        return new InventoryMovement(
            Guid.NewGuid(),
            inventoryItemId,
            MovementType.Receipt,
            movementDate,
            stockQuantity,
            packageQuantity,
            unitPriceInStockUnit,
            amount,
            sourceType,
            sourceReferenceId,
            fromToolStatus: null,
            toToolStatus: null,
            reason: null,
            note: note,
            quantityPerPackage: quantityPerPackage,
            packageUnitId: packageUnitId);
    }

    public static InventoryMovement CreateToolPurchase(
        Guid inventoryItemId,
        DateTimeOffset movementDate,
        int quantity,
        decimal? unitPrice,
        decimal? amount,
        MovementSourceType sourceType = MovementSourceType.PrivatePurchase,
        Guid? sourceReferenceId = null,
        string? note = null)
    {
        return new InventoryMovement(
            Guid.NewGuid(),
            inventoryItemId,
            MovementType.ToolPurchase,
            movementDate,
            quantity,
            packageQuantity: null,
            unitPrice: unitPrice,
            amount: amount,
            sourceType,
            sourceReferenceId,
            fromToolStatus: null,
            toToolStatus: null,
            reason: null,
            note: note);
    }

    internal static InventoryMovement CreateAdjustment(
        Guid inventoryItemId,
        DateTimeOffset movementDate,
        decimal delta,
        string reason,
        decimal? unitPrice = null,
        decimal? amount = null,
        string? note = null)
    {
        return new InventoryMovement(
            Guid.NewGuid(),
            inventoryItemId,
            MovementType.Adjustment,
            movementDate,
            delta,
            packageQuantity: null,
            unitPrice: unitPrice,
            amount: amount,
            MovementSourceType.StockCorrection,
            sourceReferenceId: null,
            fromToolStatus: null,
            toToolStatus: null,
            reason: reason,
            note: note);
    }

    internal static InventoryMovement CreateConsumption(
        Guid inventoryItemId,
        DateTimeOffset movementDate,
        decimal quantity,
        MovementSourceType sourceType = MovementSourceType.TaskUsage,
        Guid? sourceReferenceId = null,
        string? note = null)
    {
        return new InventoryMovement(
            Guid.NewGuid(),
            inventoryItemId,
            MovementType.Consumption,
            movementDate,
            quantity,
            packageQuantity: null,
            unitPrice: null,
            amount: null,
            sourceType,
            sourceReferenceId,
            fromToolStatus: null,
            toToolStatus: null,
            reason: null,
            note: note);
    }

    internal static InventoryMovement CreateToolStatusChange(
        Guid inventoryItemId,
        DateTimeOffset movementDate,
        int quantity,
        ToolStatus fromToolStatus,
        ToolStatus toToolStatus,
        string? note = null)
    {
        return new InventoryMovement(
            Guid.NewGuid(),
            inventoryItemId,
            MovementType.ToolStatusChange,
            movementDate,
            quantity,
            packageQuantity: null,
            unitPrice: null,
            amount: null,
            MovementSourceType.StockCorrection,
            sourceReferenceId: null,
            fromToolStatus: fromToolStatus,
            toToolStatus: toToolStatus,
            reason: null,
            note: note);
    }
}
