using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class CampaignItem : BaseAuditableEntity
{
    private readonly List<InputDemand> _inputDemands = [];
    private readonly List<SupplierDeliveryLine> _supplierDeliveryLines = [];
    private readonly List<InputHandoverLine> _inputHandoverLines = [];

    private CampaignItem()
    {
    }

    private CampaignItem(
        Guid id,
        Guid inputCampaignId,
        Guid inputProductId,
        Guid unitId,
        decimal estimatedUnitPrice,
        decimal? offeredQuantity,
        string? supplierReference,
        DateOnly? expectedDeliveryDate)
        : base(id)
    {
        InputCampaignId = inputCampaignId;
        InputProductId = inputProductId;
        UnitId = unitId;
        EstimatedUnitPrice = estimatedUnitPrice;
        OfferedQuantity = offeredQuantity;
        SupplierReference = supplierReference;
        ExpectedDeliveryDate = expectedDeliveryDate;
    }

    public Guid InputCampaignId { get; private set; }

    public Guid InputProductId { get; private set; }

    public Guid UnitId { get; private set; }

    public Guid? StockUnitIdSnapshot { get; private set; }

    public decimal? ConversionFactorSnapshot { get; private set; }

    public decimal EstimatedUnitPrice { get; private set; }

    public decimal? OfferedQuantity { get; private set; }

    public decimal? PurchasedQuantity { get; private set; }

    public decimal? UnitPrice { get; private set; }

    public string? SupplierReference { get; private set; }

    public DateOnly? ExpectedDeliveryDate { get; private set; }

    public InputCampaign? InputCampaign { get; private set; }

    public InputProduct? InputProduct { get; private set; }

    public Unit? Unit { get; private set; }

    internal void FreezeUnits(Guid stockUnitId, decimal factor)
    {
        StockUnitIdSnapshot = stockUnitId;
        ConversionFactorSnapshot = factor;
    }

    public bool HasValidUnitsForHandover() => UnitPrice.HasValue && HasValidUnits();

    private bool HasValidUnits() =>
        (StockUnitIdSnapshot is null && ConversionFactorSnapshot is null) ||
        (StockUnitIdSnapshot is Guid id &&
         ConversionFactorSnapshot is decimal factor && IsValidConversion(id, factor));

    public bool IsValidConversion(Guid stockUnitId, decimal factor) =>
        stockUnitId != Guid.Empty && factor is > 0m and <= 99_999_999_999_999.9999m &&
        decimal.Round(factor, 4) == factor && (stockUnitId != UnitId || factor == 1m);

    public bool CanReceiveInto(InventoryItem stock)
    {
        if (stock.ItemType != InventoryItemType.ConsumableMaterial || stock.Status != InventoryItemStatus.Active ||
            !HasValidUnits())
        {
            return false;
        }

        if (StockUnitIdSnapshot.HasValue)
        {
            return stock.InputProductId == InputProductId && stock.StockUnitId == StockUnitIdSnapshot;
        }

        // Historical campaigns retain the package matching rules in effect before snapshots.
        var matchesPackage = stock.PurchasePackageUnitId is { } packageUnitId
            ? packageUnitId == UnitId
            : Unit is not null &&
                (string.Equals(stock.PurchasePackage, Unit.Code, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(stock.PurchasePackage, Unit.Name, StringComparison.OrdinalIgnoreCase));
        return (stock.StockUnitId == UnitId || matchesPackage) &&
            (!stock.InputProductId.HasValue || stock.InputProductId == InputProductId);
    }

    public Result ReceiveInto(InventoryItem stock, decimal quantity, DateTimeOffset now, Guid lineId)
    {
        if (!CanReceiveInto(stock) || UnitPrice is not decimal price)
        {
            return Result.Failure(InputCoordinationErrors.IncompatibleInventoryItem);
        }

        decimal? factor = ConversionFactorSnapshot ?? (stock.StockUnitId == UnitId ? (decimal?)null : stock.ConversionFactor);
        return stock.RecordCooperativeReceipt(quantity, price, now, lineId, factor);
    }

    internal void ApplyDraftItem(CampaignItem proposed)
    {
        UnitId = proposed.UnitId;
        EstimatedUnitPrice = proposed.EstimatedUnitPrice;
        OfferedQuantity = proposed.OfferedQuantity;
    }

    public IReadOnlyCollection<InputDemand> InputDemands => _inputDemands.AsReadOnly();

    public IReadOnlyCollection<SupplierDeliveryLine> SupplierDeliveryLines => _supplierDeliveryLines.AsReadOnly();

    public IReadOnlyCollection<InputHandoverLine> InputHandoverLines => _inputHandoverLines.AsReadOnly();

    public static Result<CampaignItem> Create(
        Guid inputCampaignId,
        Guid inputProductId,
        Guid unitId,
        decimal estimatedUnitPrice,
        decimal? offeredQuantity = null,
        string? supplierReference = null,
        DateOnly? expectedDeliveryDate = null,
        Guid? id = null)
    {
        if (estimatedUnitPrice < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(estimatedUnitPrice), "Estimated unit price cannot be negative.");
        }

        var item = new CampaignItem(
            id ?? Guid.NewGuid(),
            inputCampaignId,
            inputProductId,
            unitId,
            estimatedUnitPrice,
            offeredQuantity,
            string.IsNullOrWhiteSpace(supplierReference) ? null : supplierReference.Trim(),
            expectedDeliveryDate);

        return Result.Success(item);
    }

    public Result RecordPurchase(
        decimal purchasedQuantity,
        decimal unitPrice,
        string? supplierReference = null,
        DateOnly? expectedDeliveryDate = null)
    {
        if (!HasValidUnits())
        {
            return Result.Failure(InputCoordinationErrors.InvalidRequest);
        }

        if (purchasedQuantity < 0 || unitPrice < 0)
        {
            return Result.Failure(CampaignItemErrors.PurchasedQuantityAndPriceRequired);
        }

        PurchasedQuantity = purchasedQuantity;
        UnitPrice = unitPrice;

        if (!string.IsNullOrWhiteSpace(supplierReference))
        {
            SupplierReference = supplierReference.Trim();
        }

        if (expectedDeliveryDate.HasValue)
        {
            ExpectedDeliveryDate = expectedDeliveryDate;
        }

        return Result.Success();
    }

    internal void AttachDemand(InputDemand demand)
    {
        if (!_inputDemands.Any(d => d.Id == demand.Id))
        {
            _inputDemands.Add(demand);
        }
    }

    internal void AttachDeliveryLine(SupplierDeliveryLine line)
    {
        if (!_supplierDeliveryLines.Any(l => l.Id == line.Id))
        {
            _supplierDeliveryLines.Add(line);
        }
    }
}
