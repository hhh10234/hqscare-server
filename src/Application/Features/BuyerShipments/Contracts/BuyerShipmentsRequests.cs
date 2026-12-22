using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.BuyerShipments.Contracts;

public sealed record RecordShipmentRequest(string ShipmentCode, DateOnly? ShipmentDate, string? Note, IReadOnlyList<ShipmentLineBody> Lines,
    IReadOnlyList<Guid> UploadIds, IReadOnlyDictionary<string, string> UploadRowVersions, bool ConfirmAboveTolerance = false);

public sealed record ShipmentLineBody(Guid DeliveryLotId, decimal? Quantity);

public sealed record RecordBuyerReturnRequest(DateOnly? ReturnDate, BuyerReturnReason? ReasonGroup, string? Note, IReadOnlyList<ReturnLineBody> Lines);

public sealed record ReturnLineBody(Guid ShipmentLineId, decimal? Quantity);
