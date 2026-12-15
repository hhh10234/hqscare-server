using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class InputHandoverLine : BaseAuditableEntity
{
    private InputHandoverLine()
    {
    }

    private InputHandoverLine(
        Guid id,
        Guid inputHandoverId,
        Guid campaignItemId,
        decimal handoverQuantity,
        decimal? receivedQuantity,
        string? discrepancyReason)
        : base(id)
    {
        InputHandoverId = inputHandoverId;
        CampaignItemId = campaignItemId;
        HandoverQuantity = handoverQuantity;
        ReceivedQuantity = receivedQuantity;
        DiscrepancyReason = discrepancyReason;
    }

    public Guid InputHandoverId { get; private set; }

    public Guid CampaignItemId { get; private set; }

    public decimal HandoverQuantity { get; private set; }

    public decimal? ReceivedQuantity { get; private set; }

    public string? DiscrepancyReason { get; private set; }

    public InputHandover? InputHandover { get; internal set; }

    public CampaignItem? CampaignItem { get; private set; }

    public static Result<InputHandoverLine> Create(
        Guid inputHandoverId,
        Guid campaignItemId,
        decimal handoverQuantity,
        Guid? id = null)
    {
        if (handoverQuantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(handoverQuantity), "Handover quantity must be greater than zero.");
        }

        var line = new InputHandoverLine(
            id ?? Guid.NewGuid(),
            inputHandoverId,
            campaignItemId,
            handoverQuantity,
            null,
            null);

        return Result.Success(line);
    }

    public Result Confirm(decimal receivedQuantity, string? discrepancyReason)
    {
        if (ReceivedQuantity.HasValue || (InputHandover is not null && InputHandover.Status == HandoverStatus.Confirmed))
        {
            return Result.Failure(InputHandoverErrors.InvalidHandoverStatus);
        }

        if (receivedQuantity < 0)
        {
            return Result.Failure(InputHandoverErrors.ReceivedQuantityRequired);
        }

        if (receivedQuantity != HandoverQuantity && string.IsNullOrWhiteSpace(discrepancyReason))
        {
            return Result.Failure(InputHandoverErrors.DiscrepancyReasonRequired);
        }

        ReceivedQuantity = receivedQuantity;
        DiscrepancyReason = string.IsNullOrWhiteSpace(discrepancyReason) ? null : discrepancyReason.Trim();

        return Result.Success();
    }

    internal void ApplyConfirmation(decimal receivedQuantity, string? discrepancyReason)
    {
        ReceivedQuantity = receivedQuantity;
        DiscrepancyReason = string.IsNullOrWhiteSpace(discrepancyReason) ? null : discrepancyReason.Trim();
    }
}
