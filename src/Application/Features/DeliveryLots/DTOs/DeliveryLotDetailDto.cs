using HQSCare.Application.Features.HarvestRecords.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.DeliveryLots.DTOs;

public sealed record DeliveryLotDetailDto(Guid Id, string LotCode, Guid MemberOrchardId, Guid SupplyRequestItemId,
    Guid CropSeasonId, Guid ZoneId, Guid? HarvestRecordId, Guid? SupplementaryRequestId, DateOnly DeliveryDate,
    decimal DeliveredQuantity, string DeliveryInformation, DateTimeOffset DeliveredAt, DeliveryLotStatus Status,
    decimal? AcceptedQuantity, decimal? RejectedQuantity, string? QualityResult, string? Grade, string? RejectionReason,
    DateTimeOffset? InspectedAt, Guid? InspectedBy, string? DeliveryTripReference, string? CancellationReason,
    DateTimeOffset? CancelledAt, byte[] RowVersion)
{
    // AMENDMENT-v0.7 §A2–A3: weighing, the owner's response and the disposition of rejected quantity.
    public decimal? ReceivedQuantity { get; init; }
    public DateTimeOffset? ReceivedAt { get; init; }
    public string? WeighingNote { get; init; }
    public DateTimeOffset? ReceiptAcknowledgedAt { get; init; }
    public string? ReceiptDisputeReason { get; init; }
    public DateTimeOffset? ReceiptDisputedAt { get; init; }
    public decimal? Shrinkage => ReceivedQuantity is null ? null : DeliveredQuantity - ReceivedQuantity.Value;
    public decimal? DowngradedQuantity { get; init; }
    public decimal? ReturnedQuantity { get; init; }
    public decimal? DestroyedQuantity { get; init; }
    public string? DestructionReason { get; init; }

    public PhiAssessmentDto PhiAssessment { get; init; } = PhiAssessmentPresentation.Unavailable;
    public bool HasPhiWarning => !PhiAssessment.PermitsDelivery;
    public string? PhiWarningDetails => PhiAssessmentPresentation.WarningDetails(PhiAssessment);
}
