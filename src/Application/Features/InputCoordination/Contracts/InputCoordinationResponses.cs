using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InputCoordination.Contracts;

public sealed record CampaignExportResponse(Stream Content, string FileName, string ContentType);

public sealed record CoordinationDocumentResponse(Guid Id, string TargetType, Guid TargetId, string FileName, string ContentType, long FileSize);

public sealed record CoordinationDocumentDownloadResponse(Stream Content, string FileName, string ContentType);

public sealed record CoordinationResourceResponse(Guid Id);

public sealed record CampaignSummaryResponse(Guid Id, string CampaignName, InputCampaignMode Mode,
    InputCampaignStatus StoredStatus, InputCampaignStatus EffectiveStatus, DateOnly RegistrationDeadline, byte[] Version,
    string CampaignCode, DateOnly? RegistrationStartDate, DateOnly? ExpectedDeliveryDate);

public sealed record CampaignDetailResponse(Guid Id, string CampaignName, InputCampaignMode Mode,
    InputCampaignStatus StoredStatus, InputCampaignStatus EffectiveStatus, DateOnly RegistrationDeadline,
    string SupplierArrangement, string? DeliveryWindowNote, string? Notes, byte[] Version, DateOnly ServerBusinessDate,
    string CampaignCode, DateOnly? RegistrationStartDate, DateOnly? ExpectedDeliveryDate);

public sealed record CampaignItemResponse(Guid Id, Guid InputProductId, string ProductName, Guid UnitId,
    string UnitCode, string UnitName, decimal EstimatedUnitPrice, decimal? OfferedQuantity,
    decimal? PurchasedQuantity, decimal? UnitPrice, string? SupplierReference, DateOnly? ExpectedDeliveryDate)
{
    public Guid? StockUnitIdAtPublication { get; init; }
    public decimal? ConversionFactorAtPublication { get; init; }
}

public sealed record InputDemandResponse(Guid Id, Guid CampaignItemId, Guid TargetOrchardId,
    string OrchardName, decimal RequestedQuantity, decimal? AllocatedQuantity, DateOnly RegistrationDate, byte[] Version);

public sealed record CampaignItemBalanceResponse(Guid Id, string ProductName, Guid UnitId, string UnitName,
    decimal RequestedTotal, decimal AllocatedTotal, decimal? PurchasedQuantity, decimal SupplierReceivedTotal,
    decimal HandedOverTotal, decimal ConfirmedReceivedTotal, decimal? UnallocatedQuantity, decimal RemainingSupplierStock);

public sealed record SupplierDeliveryResponse(Guid Id, Guid CampaignId, string DeliveryReference,
    DateOnly DeliveryDate, string? Note, int LineCount);

public sealed record SupplierDeliveryLineResponse(Guid Id, Guid CampaignItemId, string ProductName,
    Guid UnitId, string UnitName, decimal ReceivedQuantity, string? Note);

public sealed record InputHandoverResponse(Guid Id, Guid CampaignId, Guid TargetOrchardId,
    string OrchardName, string HandoverCode, DateOnly HandoverDate, string? Notes,
    HandoverStatus Status, Guid? ConfirmedBy, DateTimeOffset? ConfirmedAt, byte[] Version, int LineCount);

public sealed record InputHandoverLineResponse(Guid Id, Guid CampaignItemId, string ProductName, Guid UnitId,
    string UnitName, decimal HandoverQuantity, decimal? ReceivedQuantity, string? DiscrepancyReason,
    Guid? InventoryItemId, decimal? StockQuantity, decimal? StockUnitPrice)
{
    public Guid InputProductId { get; init; }
    public Guid? StockUnitIdAtPublication { get; init; }
    public decimal? ConversionFactorAtPublication { get; init; }
}
