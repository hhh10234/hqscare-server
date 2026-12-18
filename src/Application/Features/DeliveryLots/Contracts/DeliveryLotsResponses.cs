using HQSCare.Application.Features.HarvestRecords.Common;
using HQSCare.Application.Features.HarvestRecords.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.DeliveryLots.Contracts;

public sealed record CreatedDeliveryLotResponse
{
    private readonly Func<byte[]> _version;
    public Guid Id { get; }
    public string LotCode { get; }
    public decimal DeliveredQuantity { get; }
    public HQSCare.Domain.Enums.DeliveryLotStatus Status { get; init; } = HQSCare.Domain.Enums.DeliveryLotStatus.Delivered;
    public byte[] RowVersion => _version();
    public CreatedDeliveryLotResponse(Guid id, string lotCode, decimal deliveredQuantity, Func<byte[]> version)
    {
        Id = id;
        LotCode = lotCode;
        DeliveredQuantity = deliveredQuantity;
        _version = version;
    }
}

public sealed record InspectedDeliveryLotResponse
{
    private readonly Func<byte[]> _version;
    public Guid Id { get; }
    public decimal AcceptedQuantity { get; }
    public decimal RejectedQuantity { get; }
    public DeliveryLotStatus Status { get; } = DeliveryLotStatus.Inspected;
    public byte[] RowVersion => _version();
    public InspectedDeliveryLotResponse(Guid id, decimal acceptedQuantity, decimal rejectedQuantity, Func<byte[]> version)
    {
        Id = id;
        AcceptedQuantity = acceptedQuantity;
        RejectedQuantity = rejectedQuantity;
        _version = version;
    }
}

public sealed record DeliveryLotDetailResponse(Guid Id, string LotCode, Guid MemberOrchardId, Guid SupplyRequestItemId,
    Guid CropSeasonId, Guid ZoneId, Guid? HarvestRecordId, Guid? SupplementaryRequestId, DateOnly DeliveryDate,
    decimal DeliveredQuantity, string DeliveryInformation, DateTimeOffset DeliveredAt, DeliveryLotStatus Status,
    decimal? AcceptedQuantity, decimal? RejectedQuantity, string? QualityResult, string? Grade, string? RejectionReason,
    DateTimeOffset? InspectedAt, Guid? InspectedBy, string? DeliveryTripReference, string? CancellationReason,
    DateTimeOffset? CancelledAt, byte[] RowVersion)
{
    public PhiAssessmentResponse PhiAssessment { get; init; } = PhiAssessmentPresentation.Unavailable;
    public bool HasPhiWarning => !PhiAssessment.PermitsDelivery;
    public string? PhiWarningDetails => PhiAssessmentPresentation.WarningDetails(PhiAssessment);
}

public sealed record DeliveryLotMutationResponse
{
    private readonly Func<byte[]> _version;
    public Guid Id { get; }
    public DeliveryLotStatus Status { get; }
    public decimal DeliveredQuantity { get; }
    public byte[] RowVersion => _version();
    public DeliveryLotMutationResponse(Guid id, DeliveryLotStatus status, decimal deliveredQuantity, Func<byte[]> version)
    {
        Id = id;
        Status = status;
        DeliveredQuantity = deliveredQuantity;
        _version = version;
    }
}
