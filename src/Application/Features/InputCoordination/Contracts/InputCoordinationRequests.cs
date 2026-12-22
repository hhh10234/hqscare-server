using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.InputCoordination.Contracts;

public sealed record CampaignItemInput(Guid InputProductId, Guid UnitId, decimal? EstimatedUnitPrice, decimal? OfferedQuantity = null);

public sealed record CreateCampaignInput(string? CampaignName, InputCampaignMode Mode, string? SupplierArrangement, DateOnly? RegistrationDeadline, IReadOnlyList<CampaignItemInput>? Items, string? DeliveryWindowNote = null, string? Notes = null, DateOnly? RegistrationStartDate = null, DateOnly? ExpectedDeliveryDate = null);

public sealed record CampaignVersionInput(byte[]? ExpectedVersion);

public sealed record UpdateInputCampaignDraftRequest(byte[]? ExpectedVersion, CreateCampaignInput? Campaign);

public sealed record ChangeInputCampaignStatusRequest(byte[]? ExpectedVersion, string? Reason);

public sealed record RegisterDemandInput(Guid TargetOrchardId, Guid CampaignItemId, decimal? RequestedQuantity);

public sealed record UpdateDemandInput(decimal? RequestedQuantity, string? Reason, byte[]? ExpectedVersion);

public sealed record WithdrawDemandInput(string? Reason, byte[]? ExpectedVersion);

public sealed record PurchaseItemInput(Guid CampaignItemId, decimal? PurchasedQuantity, decimal? UnitPrice, string? SupplierReference, DateOnly? ExpectedDeliveryDate);

public sealed record ConfirmPurchaseInput(byte[]? ExpectedVersion, IReadOnlyList<PurchaseItemInput>? Items);

public sealed record AllocationInput(Guid DemandId, decimal? AllocatedQuantity);

public sealed record SetAllocationsInput(byte[]? ExpectedVersion, string? Reason, IReadOnlyList<AllocationInput>? Allocations);

public sealed record SupplierLineInput(Guid CampaignItemId, decimal? ReceivedQuantity, string? Note = null);

public sealed record CreateSupplierDeliveryInput(byte[]? ExpectedVersion, string? DeliveryReference, DateOnly? DeliveryDate, IReadOnlyList<SupplierLineInput>? Lines, string? Note = null, bool ConfirmedExcess = false);

public sealed record HandoverLineInput(Guid CampaignItemId, decimal? HandoverQuantity);

public sealed record CreateHandoverInput(byte[]? ExpectedVersion, Guid TargetOrchardId, string? HandoverCode, DateOnly? HandoverDate, IReadOnlyList<HandoverLineInput>? Lines, string? Notes = null);

public sealed record ConfirmHandoverLineInput(Guid HandoverLineId, decimal? ReceivedQuantity, string? DiscrepancyReason = null, Guid? InventoryItemId = null, byte[]? ExpectedInventoryVersion = null);

public sealed record ConfirmHandoverInput(byte[]? ExpectedVersion, IReadOnlyList<ConfirmHandoverLineInput>? Lines);

public sealed record UploadCoordinationDocumentRequest(string? FileName, byte[]? Content);
