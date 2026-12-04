using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InputCoordination.DTOs;

public sealed record CoordinationResourceDto(Guid Id);
public sealed record CampaignSummaryDto(Guid Id, string CampaignName, InputCampaignMode Mode,
    InputCampaignStatus StoredStatus, InputCampaignStatus EffectiveStatus, DateOnly RegistrationDeadline, byte[] Version,
    string CampaignCode, DateOnly? RegistrationStartDate, DateOnly? ExpectedDeliveryDate);
public sealed record CampaignDetailDto(Guid Id, string CampaignName, InputCampaignMode Mode,
    InputCampaignStatus StoredStatus, InputCampaignStatus EffectiveStatus, DateOnly RegistrationDeadline,
    string SupplierArrangement, string? DeliveryWindowNote, string? Notes, byte[] Version, DateOnly ServerBusinessDate,
    string CampaignCode, DateOnly? RegistrationStartDate, DateOnly? ExpectedDeliveryDate);
public sealed record CampaignItemDto(Guid Id, Guid InputProductId, string ProductName, Guid UnitId,
    string UnitCode, string UnitName, decimal EstimatedUnitPrice, decimal? OfferedQuantity,
    decimal? PurchasedQuantity, decimal? UnitPrice, string? SupplierReference, DateOnly? ExpectedDeliveryDate);
public sealed record InputDemandDto(Guid Id, Guid CampaignItemId, Guid TargetOrchardId, string OrchardCode,
    string OrchardName, decimal RequestedQuantity, decimal? AllocatedQuantity, DateOnly RegistrationDate, byte[] Version);
public sealed record CampaignItemBalanceDto(Guid Id, string ProductName, Guid UnitId, string UnitName,
    decimal RequestedTotal, decimal AllocatedTotal, decimal? PurchasedQuantity, decimal SupplierReceivedTotal,
    decimal HandedOverTotal, decimal ConfirmedReceivedTotal, decimal? UnallocatedQuantity, decimal RemainingSupplierStock);
public sealed record SupplierDeliveryDto(Guid Id, Guid CampaignId, string DeliveryReference,
    DateOnly DeliveryDate, string? Note, int LineCount);
public sealed record SupplierDeliveryLineDto(Guid Id, Guid CampaignItemId, string ProductName,
    Guid UnitId, string UnitName, decimal ReceivedQuantity, string? Note);
public sealed record InputHandoverDto(Guid Id, Guid CampaignId, Guid TargetOrchardId, string OrchardCode,
    string OrchardName, string HandoverCode, DateOnly HandoverDate, string? Notes,
    HandoverStatus Status, Guid? ConfirmedBy, DateTimeOffset? ConfirmedAt, byte[] Version, int LineCount);
public sealed record InputHandoverLineDto(Guid Id, Guid CampaignItemId, string ProductName, Guid UnitId,
    string UnitName, decimal HandoverQuantity, decimal? ReceivedQuantity, string? DiscrepancyReason,
    Guid? InventoryItemId, decimal? StockQuantity, decimal? StockUnitPrice);
