namespace HQSCare.Application.Features.DeliveryLots.Contracts;

public sealed record InspectDeliveryLotRequest(byte[] RowVersion, decimal? AcceptedQuantity, decimal? RejectedQuantity,
    string QualityResult, string? Grade, string? RejectionReason);

public sealed record CreateDeliveryLotRequest(string LotCode, Guid SupplyRequestItemId, Guid CropSeasonId, Guid ZoneId,
    Guid? HarvestRecordId, Guid? SupplementaryRequestId, DateOnly? DeliveryDate, decimal? DeliveredQuantity, string DeliveryInformation,
    string? DeliveryTripReference = null, bool ConfirmAboveAllocation = false);

public sealed record UpdateDeliveryLotRequest(byte[] RowVersion, string? Reason, DateOnly? DeliveryDate, decimal? DeliveredQuantity,
    string DeliveryInformation, string? DeliveryTripReference = null, bool ConfirmAboveAllocation = false);

public sealed record CancelDeliveryLotRequest(byte[] RowVersion, string? Reason);

public sealed record CorrectInspectionRequest(byte[] RowVersion, string? Reason, decimal? AcceptedQuantity, decimal? RejectedQuantity,
    string QualityResult, string? Grade, string? RejectionReason);
