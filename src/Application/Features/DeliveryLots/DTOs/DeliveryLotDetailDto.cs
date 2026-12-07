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
    public PhiAssessmentDto PhiAssessment { get; init; } = PhiAssessmentPresentation.Unavailable;
    public bool HasPhiWarning => !PhiAssessment.PermitsDelivery;
    public string? PhiWarningDetails => PhiAssessmentPresentation.WarningDetails(PhiAssessment);
}
