using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class SupplierDelivery : BaseAuditableEntity
{
    private readonly List<SupplierDeliveryLine> _deliveryLines = [];

    private SupplierDelivery()
    {
    }

    private SupplierDelivery(
        Guid id,
        Guid inputCampaignId,
        string deliveryReference,
        DateOnly deliveryDate,
        string? note)
        : base(id)
    {
        InputCampaignId = inputCampaignId;
        DeliveryReference = deliveryReference;
        DeliveryDate = deliveryDate;
        Note = note;
    }

    public Guid InputCampaignId { get; private set; }

    public string DeliveryReference { get; private set; } = string.Empty;

    public DateOnly DeliveryDate { get; private set; }

    public string? Note { get; private set; }

    public InputCampaign? InputCampaign { get; private set; }

    public IReadOnlyCollection<SupplierDeliveryLine> SupplierDeliveryLines => _deliveryLines.AsReadOnly();

    public static Result<SupplierDelivery> Create(
        Guid inputCampaignId,
        string deliveryReference,
        DateOnly deliveryDate,
        string? note = null,
        Guid? id = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deliveryReference);

        var delivery = new SupplierDelivery(
            id ?? Guid.NewGuid(),
            inputCampaignId,
            deliveryReference.Trim(),
            deliveryDate,
            string.IsNullOrWhiteSpace(note) ? null : note.Trim());

        return Result.Success(delivery);
    }

    public Result<SupplierDeliveryLine> AddLine(
        Guid campaignItemId,
        decimal receivedQuantity,
        CampaignItem campaignItem,
        decimal priorReceivedOtherDeliveries,
        string? note = null,
        bool confirmedExcess = false)
    {
        if (receivedQuantity <= 0)
        {
            return Result.Failure<SupplierDeliveryLine>(SupplierDeliveryErrors.ReceivedQuantityMustBePositive);
        }

        if (priorReceivedOtherDeliveries < 0)
        {
            return Result.Failure<SupplierDeliveryLine>(SupplierDeliveryErrors.InvalidPriorReceivedQuantity);
        }

        if (campaignItem is null || campaignItem.Id != campaignItemId)
        {
            return Result.Failure<SupplierDeliveryLine>(CampaignItemErrors.NotFound(campaignItem?.Id ?? Guid.Empty));
        }

        decimal totalReceived = priorReceivedOtherDeliveries +
            _deliveryLines.Where(l => l.CampaignItemId == campaignItemId).Sum(l => l.ReceivedQuantity) +
            receivedQuantity;

        if (campaignItem.PurchasedQuantity.HasValue && totalReceived > campaignItem.PurchasedQuantity.Value)
        {
            if (string.IsNullOrWhiteSpace(Note))
            {
                return Result.Failure<SupplierDeliveryLine>(SupplierDeliveryErrors.ExcessDeliveryNoteRequired);
            }

            if (!confirmedExcess)
            {
                return Result.Failure<SupplierDeliveryLine>(SupplierDeliveryErrors.ExcessReceiptConfirmationRequired);
            }
        }

        var lineResult = SupplierDeliveryLine.Create(
            Id,
            campaignItemId,
            receivedQuantity,
            note);

        if (lineResult.IsFailure)
        {
            return lineResult;
        }

        _deliveryLines.Add(lineResult.Value);
        campaignItem.AttachDeliveryLine(lineResult.Value);
        return lineResult;
    }
}
