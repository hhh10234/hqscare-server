using HQSCare.Domain.Common;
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

    public decimal EstimatedUnitPrice { get; private set; }

    public decimal? OfferedQuantity { get; private set; }

    public decimal? PurchasedQuantity { get; private set; }

    public decimal? UnitPrice { get; private set; }

    public string? SupplierReference { get; private set; }

    public DateOnly? ExpectedDeliveryDate { get; private set; }

    public InputCampaign? InputCampaign { get; private set; }

    public InputProduct? InputProduct { get; private set; }

    public Unit? Unit { get; private set; }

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
