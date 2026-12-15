using System.Text;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed partial class InventoryItem : BaseEntity
{
    private readonly List<InventoryMovement> _movements = [];

    private InventoryItem()
    {
    }

    private InventoryItem(
        Guid id,
        Guid memberOrchardId,
        InventoryItemType itemType,
        string itemName,
        Guid stockUnitId,
        decimal conversionFactor,
        Guid? inputProductId,
        Guid? purchasePackageUnitId)
        : base(id)
    {
        MemberOrchardId = memberOrchardId;
        ItemType = itemType;
        ItemName = NormalizeItemName(itemName);
        StockUnitId = stockUnitId;
        ConversionFactor = conversionFactor;
        InputProductId = inputProductId;
        PurchasePackage = null;
        PurchasePackageUnitId = purchasePackageUnitId;
        OnHandQuantity = 0m;
        ReservedQuantity = 0m;
        AvailableQuantity = 0m;
        DamagedQuantity = 0m;
        LostQuantity = 0m;
        RetiredQuantity = 0m;
        WeightedAverageCost = null;
        Status = InventoryItemStatus.Active;
    }

    public const int MaxItemNameLength = 150;
    public const int MaxPurchasePackageLength = 100;

    public Guid MemberOrchardId { get; private set; }

    public InventoryItemType ItemType { get; private set; }

    public string ItemName { get; private set; } = string.Empty;

    public Guid StockUnitId { get; private set; }

    public Guid? InputProductId { get; private set; }

    public string? PurchasePackage { get; private set; }

    public Guid? PurchasePackageUnitId { get; private set; }

    public decimal ConversionFactor { get; private set; } = 1.0m;

    public decimal OnHandQuantity { get; private set; }

    public decimal ReservedQuantity { get; private set; }

    public decimal AvailableQuantity { get; private set; }

    public decimal DamagedQuantity { get; private set; }

    public decimal LostQuantity { get; private set; }

    public decimal RetiredQuantity { get; private set; }

    public decimal? WeightedAverageCost { get; private set; }

    public InventoryItemStatus Status { get; private set; } = InventoryItemStatus.Active;

    public byte[] RowVersion { get; private set; } = [];

    public MemberOrchard? MemberOrchard { get; private set; }

    public Unit? StockUnit { get; private set; }

    public Unit? PurchasePackageUnit { get; private set; }

    public InputProduct? InputProduct { get; private set; }

    public IReadOnlyCollection<InventoryMovement> Movements => _movements.AsReadOnly();

    public decimal MaterialAvailableQuantity => OnHandQuantity - ReservedQuantity;

    // Duplicate-name check compares normalized names (SPEC §22.6).
    public static string NormalizeItemName(string itemName)
    {
        string trimmed = itemName.Trim();
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(trimmed.Length);
        bool previousWasWhitespace = false;

        foreach (char ch in trimmed)
        {
            if (char.IsWhiteSpace(ch))
            {
                if (!previousWasWhitespace)
                {
                    builder.Append(' ');
                    previousWasWhitespace = true;
                }
            }
            else
            {
                builder.Append(ch);
                previousWasWhitespace = false;
            }
        }

        return builder.ToString();
    }

    public static Result<InventoryItem> CreateConsumableMaterial(
        Guid memberOrchardId,
        string itemName,
        Guid stockUnitId,
        decimal conversionFactor = 1.0m,
        Guid? inputProductId = null,
        Guid? purchasePackageUnitId = null)
    {
        if (string.IsNullOrWhiteSpace(itemName))
        {
            return Result.Failure<InventoryItem>(InventoryItemErrors.ItemNameRequired);
        }

        if (conversionFactor <= 0m)
        {
            return Result.Failure<InventoryItem>(InventoryItemErrors.InvalidConversionFactor);
        }

        if (purchasePackageUnitId == stockUnitId && conversionFactor != 1.0m)
        {
            return Result.Failure<InventoryItem>(InventoryItemErrors.InvalidPackageSize);
        }

        var item = new InventoryItem(
            Guid.NewGuid(),
            memberOrchardId,
            InventoryItemType.ConsumableMaterial,
            itemName,
            stockUnitId,
            conversionFactor,
            inputProductId,
            purchasePackageUnitId);

        return Result.Success(item);
    }

    public static Result<InventoryItem> CreateReusableTool(
        Guid memberOrchardId,
        string itemName,
        Guid stockUnitId,
        Guid? inputProductId = null)
    {
        if (string.IsNullOrWhiteSpace(itemName))
        {
            return Result.Failure<InventoryItem>(InventoryItemErrors.ItemNameRequired);
        }

        var item = new InventoryItem(
            Guid.NewGuid(),
            memberOrchardId,
            InventoryItemType.ReusableTool,
            itemName,
            stockUnitId,
            1.0m,
            inputProductId,
            purchasePackageUnitId: null);

        return Result.Success(item);
    }

    public Result RecordStockReceipt(
        decimal packageQuantity,
        decimal packagePrice,
        DateTimeOffset movementDate,
        MovementSourceType sourceType = MovementSourceType.PrivatePurchase,
        Guid? sourceReferenceId = null,
        string? note = null,
        decimal? quantityPerPackage = null,
        Guid? packageUnitId = null)
    {
        if (ItemType != InventoryItemType.ConsumableMaterial)
        {
            return Result.Failure(InventoryItemErrors.InvalidItemType);
        }

        if (packageQuantity <= 0m || packagePrice <= 0m)
        {
            return Result.Failure(InventoryItemErrors.InvalidReceiptPrice);
        }

        if (quantityPerPackage.HasValue != packageUnitId.HasValue)
        {
            return Result.Failure(InventoryItemErrors.InvalidPackageSize);
        }

        // A receipt may use another bag size than the item default; stock and WAC stay in the stock unit (SPEC §22.4).
        decimal effectiveQuantityPerPackage = quantityPerPackage ?? ConversionFactor;
        Guid? effectivePackageUnitId = quantityPerPackage.HasValue ? packageUnitId : PurchasePackageUnitId;

        if (effectiveQuantityPerPackage <= 0m)
        {
            return Result.Failure(InventoryItemErrors.InvalidConversionFactor);
        }

        if (effectivePackageUnitId == StockUnitId && effectiveQuantityPerPackage != 1.0m)
        {
            return Result.Failure(InventoryItemErrors.InvalidPackageSize);
        }

        decimal stockQuantity = packageQuantity * effectiveQuantityPerPackage;
        decimal unitPriceInStockUnit = packagePrice / effectiveQuantityPerPackage;
        decimal amount = Math.Round(packageQuantity * packagePrice, 2, MidpointRounding.ToEven);

        decimal previousOnHand = OnHandQuantity;
        decimal? previousWAC = WeightedAverageCost;

        if (previousOnHand <= 0m || previousWAC == null)
        {
            WeightedAverageCost = Math.Round(unitPriceInStockUnit, 4, MidpointRounding.ToEven);
        }
        else
        {
            decimal numerator = (previousOnHand * previousWAC.Value) + (stockQuantity * unitPriceInStockUnit);
            decimal denominator = previousOnHand + stockQuantity;
            WeightedAverageCost = Math.Round(numerator / denominator, 4, MidpointRounding.ToEven);
        }

        OnHandQuantity += stockQuantity;

        var movement = InventoryMovement.CreateReceipt(
            Id,
            movementDate,
            stockQuantity,
            packageQuantity,
            unitPriceInStockUnit,
            amount,
            sourceType,
            sourceReferenceId,
            note,
            quantityPerPackage: effectiveQuantityPerPackage,
            packageUnitId: effectivePackageUnitId);

        _movements.Add(movement);

        return Result.Success();
    }

    public Result RecordToolPurchase(
        int quantity,
        decimal? unitPrice,
        DateTimeOffset movementDate,
        MovementSourceType sourceType = MovementSourceType.PrivatePurchase,
        Guid? sourceReferenceId = null,
        string? note = null)
    {
        if (ItemType != InventoryItemType.ReusableTool)
        {
            return Result.Failure(InventoryItemErrors.InvalidItemType);
        }

        if (quantity <= 0)
        {
            return Result.Failure(InventoryItemErrors.InvalidToolQuantity);
        }

        if (!unitPrice.HasValue || unitPrice.Value < 0m)
        {
            return Result.Failure(InventoryItemErrors.InvalidToolPrice);
        }

        decimal amount = Math.Round(quantity * unitPrice.Value, 2, MidpointRounding.ToEven);

        AvailableQuantity += quantity;

        var movement = InventoryMovement.CreateToolPurchase(
            Id,
            movementDate,
            quantity,
            unitPrice.Value,
            amount,
            sourceType,
            sourceReferenceId,
            note);

        _movements.Add(movement);

        return Result.Success();
    }

    public Result AdjustStock(
        decimal physicalQuantity,
        string reason,
        DateTimeOffset movementDate,
        string? note = null)
    {
        if (ItemType != InventoryItemType.ConsumableMaterial)
        {
            return Result.Failure(InventoryItemErrors.InvalidItemType);
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure(InventoryItemErrors.AdjustmentReasonRequired);
        }

        if (physicalQuantity < 0m)
        {
            return Result.Failure(InventoryItemErrors.NegativePhysicalCount);
        }

        decimal delta = physicalQuantity - OnHandQuantity;
        OnHandQuantity = physicalQuantity;

        decimal? unitPrice = null;
        decimal? amount = null;

        if (delta > 0m && WeightedAverageCost.HasValue)
        {
            unitPrice = WeightedAverageCost.Value;
            amount = Math.Round(delta * WeightedAverageCost.Value, 2, MidpointRounding.ToEven);
        }

        var movement = InventoryMovement.CreateAdjustment(
            Id,
            movementDate,
            delta,
            reason.Trim(),
            unitPrice,
            amount,
            note);

        _movements.Add(movement);

        return Result.Success();
    }

    public Result ConsumeMaterial(
        decimal quantity,
        DateTimeOffset movementDate,
        MovementSourceType sourceType = MovementSourceType.TaskUsage,
        Guid? sourceReferenceId = null,
        string? note = null)
    {
        if (ItemType != InventoryItemType.ConsumableMaterial)
        {
            return Result.Failure(InventoryItemErrors.InvalidItemType);
        }

        if (quantity <= 0m)
        {
            return Result.Failure(InventoryItemErrors.InvalidReceiptPrice);
        }

        OnHandQuantity -= quantity;

        var movement = InventoryMovement.CreateConsumption(
            Id,
            movementDate,
            quantity,
            sourceType,
            sourceReferenceId,
            note);

        _movements.Add(movement);

        return Result.Success();
    }

    public Result ReserveMaterial(decimal quantity)
    {
        if (ItemType != InventoryItemType.ConsumableMaterial)
        {
            return Result.Failure(InventoryItemErrors.InvalidItemType);
        }

        if (quantity <= 0m)
        {
            return Result.Failure(CareTaskErrors.InvalidPlannedQuantity);
        }

        ReservedQuantity += quantity;
        return Result.Success();
    }

    public Result ReleaseMaterial(decimal quantity)
    {
        if (ItemType != InventoryItemType.ConsumableMaterial)
        {
            return Result.Failure(InventoryItemErrors.InvalidItemType);
        }

        if (quantity <= 0m)
        {
            return Result.Failure(CareTaskErrors.InvalidPlannedQuantity);
        }

        if (ReservedQuantity < quantity)
        {
            return Result.Failure(CareTaskErrors.InsufficientMaterialReservation);
        }

        ReservedQuantity -= quantity;
        return Result.Success();
    }

    public Result UpdateToolStatus(
        ToolStatus fromStatus,
        ToolStatus toStatus,
        int quantity,
        DateTimeOffset movementDate,
        string? note = null)
    {
        if (ItemType != InventoryItemType.ReusableTool)
        {
            return Result.Failure(InventoryItemErrors.InvalidItemType);
        }

        if (quantity <= 0)
        {
            return Result.Failure(InventoryItemErrors.InvalidToolQuantity);
        }

        if (!IsValidToolTransition(fromStatus, toStatus))
        {
            return Result.Failure(InventoryItemErrors.InvalidTransition);
        }

        decimal sourcePoolQuantity = GetToolPoolQuantity(fromStatus);

        if (sourcePoolQuantity < quantity)
        {
            return Result.Failure(InventoryItemErrors.InsufficientSourcePool);
        }

        DeductToolPool(fromStatus, quantity);
        AddToolPool(toStatus, quantity);

        var movement = InventoryMovement.CreateToolStatusChange(
            Id,
            movementDate,
            quantity,
            fromStatus,
            toStatus,
            note);

        _movements.Add(movement);

        return Result.Success();
    }

    public Result Retire()
    {
        if (Status == InventoryItemStatus.Retired)
        {
            return Result.Failure(InventoryItemErrors.AlreadyRetired);
        }

        Status = InventoryItemStatus.Retired;
        return Result.Success();
    }

    public Result Reactivate()
    {
        if (Status == InventoryItemStatus.Active)
        {
            return Result.Failure(InventoryItemErrors.AlreadyActive);
        }

        Status = InventoryItemStatus.Active;
        return Result.Success();
    }

    // The caller passes hasStockMovements and hasReceipts from database checks instead of relying on the Movements
    // collection, which is empty when it was not loaded and would then silently allow a stock unit or factor change.
    public Result UpdateDefinition(
        string itemName,
        Guid stockUnitId,
        Guid? inputProductId,
        Guid? purchasePackageUnitId,
        decimal conversionFactor,
        bool hasStockMovements,
        bool hasReceipts)
    {
        if (Status == InventoryItemStatus.Retired)
        {
            return Result.Failure(InventoryItemErrors.ItemRetired);
        }

        if (string.IsNullOrWhiteSpace(itemName))
        {
            return Result.Failure(InventoryItemErrors.ItemNameRequired);
        }

        if (conversionFactor <= 0m)
        {
            return Result.Failure(InventoryItemErrors.InvalidConversionFactor);
        }

        // Tools are tracked by type and quantity only and are not part of the shared product catalog (GBR-82).
        if (ItemType == InventoryItemType.ReusableTool
            && (inputProductId.HasValue || purchasePackageUnitId.HasValue || conversionFactor != 1.0m))
        {
            return Result.Failure(InventoryItemErrors.InvalidItemType);
        }

        if (purchasePackageUnitId.HasValue && purchasePackageUnitId == stockUnitId && conversionFactor != 1.0m)
        {
            return Result.Failure(InventoryItemErrors.InvalidPackageSize);
        }

        if (stockUnitId != StockUnitId && hasStockMovements)
        {
            return Result.Failure(InventoryItemErrors.UnitCannotBeChanged);
        }

        if (conversionFactor != ConversionFactor && hasReceipts)
        {
            return Result.Failure(InventoryItemErrors.ConversionFactorLocked);
        }

        ItemName = NormalizeItemName(itemName);
        StockUnitId = stockUnitId;
        InputProductId = inputProductId;
        PurchasePackageUnitId = purchasePackageUnitId;
        PurchasePackage = null;
        ConversionFactor = conversionFactor;
        return Result.Success();
    }

    public Result ChangeStockUnit(Guid newStockUnitId)
    {
        if (_movements.Count > 0)
        {
            return Result.Failure(InventoryItemErrors.UnitCannotBeChanged);
        }

        StockUnitId = newStockUnitId;
        return Result.Success();
    }

    private decimal GetToolPoolQuantity(ToolStatus status) => status switch
    {
        ToolStatus.Available => AvailableQuantity,
        ToolStatus.Reserved => ReservedQuantity,
        ToolStatus.InUse => ReservedQuantity,
        ToolStatus.Damaged => DamagedQuantity,
        ToolStatus.Lost => LostQuantity,
        ToolStatus.Retired => RetiredQuantity,
        _ => 0m
    };

    private static bool IsValidToolTransition(ToolStatus fromStatus, ToolStatus toStatus)
    {
        if (!Enum.IsDefined(fromStatus) || !Enum.IsDefined(toStatus))
        {
            return false;
        }

        var normalizedFrom = fromStatus == ToolStatus.InUse ? ToolStatus.Reserved : fromStatus;
        var normalizedTo = toStatus == ToolStatus.InUse ? ToolStatus.Reserved : toStatus;

        if (normalizedFrom == normalizedTo)
        {
            return false;
        }

        return (normalizedFrom, normalizedTo) switch
        {
            // Xuất mượn: Available -> Reserved (In Use)
            (ToolStatus.Available, ToolStatus.Reserved) => true,

            // Trả công cụ: Reserved -> Available
            (ToolStatus.Reserved, ToolStatus.Available) => true,

            // Báo hỏng: Available hoặc Reserved -> Damaged
            (ToolStatus.Available, ToolStatus.Damaged) => true,
            (ToolStatus.Reserved, ToolStatus.Damaged) => true,

            // Sửa chữa xong: Damaged -> Available
            (ToolStatus.Damaged, ToolStatus.Available) => true,

            // Tìm lại được: Lost -> Available (SPEC §14.3, v1.5.0)
            (ToolStatus.Lost, ToolStatus.Available) => true,

            // Báo mất: Available hoặc Reserved -> Lost
            (ToolStatus.Available, ToolStatus.Lost) => true,
            (ToolStatus.Reserved, ToolStatus.Lost) => true,

            // Thanh lý / Loại bỏ: Damaged, Lost hoặc Available -> Retired
            (ToolStatus.Damaged, ToolStatus.Retired) => true,
            (ToolStatus.Lost, ToolStatus.Retired) => true,
            (ToolStatus.Available, ToolStatus.Retired) => true,

            _ => false
        };
    }

    private void DeductToolPool(ToolStatus status, int quantity)
    {
        switch (status)
        {
            case ToolStatus.Available:
                AvailableQuantity -= quantity;
                break;
            case ToolStatus.Reserved:
            case ToolStatus.InUse:
                ReservedQuantity -= quantity;
                break;
            case ToolStatus.Damaged:
                DamagedQuantity -= quantity;
                break;
            case ToolStatus.Lost:
                LostQuantity -= quantity;
                break;
            case ToolStatus.Retired:
                RetiredQuantity -= quantity;
                break;
        }
    }

    private void AddToolPool(ToolStatus status, int quantity)
    {
        switch (status)
        {
            case ToolStatus.Available:
                AvailableQuantity += quantity;
                break;
            case ToolStatus.Reserved:
            case ToolStatus.InUse:
                ReservedQuantity += quantity;
                break;
            case ToolStatus.Damaged:
                DamagedQuantity += quantity;
                break;
            case ToolStatus.Lost:
                LostQuantity += quantity;
                break;
            case ToolStatus.Retired:
                RetiredQuantity += quantity;
                break;
        }
    }
}
