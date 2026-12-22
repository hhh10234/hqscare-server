using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class SupplierDeliveryLine : BaseAuditableEntity
{
    private SupplierDeliveryLine()
    {
    }

    private SupplierDeliveryLine(
        Guid id,
        Guid supplierDeliveryId,
        Guid campaignItemId,
        decimal receivedQuantity,
        string? note)
        : base(id)
    {
        SupplierDeliveryId = supplierDeliveryId;
        CampaignItemId = campaignItemId;
        ReceivedQuantity = receivedQuantity;
        Note = note;
    }

    public Guid SupplierDeliveryId { get; private set; }

    public Guid CampaignItemId { get; private set; }

    public decimal ReceivedQuantity { get; private set; }

    public string? Note { get; private set; }

    public SupplierDelivery? SupplierDelivery { get; private set; }

    public CampaignItem? CampaignItem { get; private set; }

    public static Result<SupplierDeliveryLine> Create(
        Guid supplierDeliveryId,
        Guid campaignItemId,
        decimal receivedQuantity,
        string? note = null,
        Guid? id = null)
    {
        if (receivedQuantity <= 0)
        {
            return Result.Failure<SupplierDeliveryLine>(SupplierDeliveryErrors.ReceivedQuantityMustBePositive);
        }

        var line = new SupplierDeliveryLine(
            id ?? Guid.NewGuid(),
            supplierDeliveryId,
            campaignItemId,
            receivedQuantity,
            string.IsNullOrWhiteSpace(note) ? null : note.Trim());

        return Result.Success(line);
    }
}
