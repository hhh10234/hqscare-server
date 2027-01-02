namespace HQSCare.Application.Features.Dashboards.Contracts;

public sealed record SafeRecordDetailResponse(
    string RecordType,
    Guid RecordId,
    string Title,
    string Status,
    SafeCareTaskDetailResponse? CareTask = null,
    SafeCropSeasonDetailResponse? CropSeason = null,
    SafeFindingDetailResponse? Finding = null,
    SafeInventoryItemDetailResponse? InventoryItem = null,
    SafeExpectedCareDetailResponse? ExpectedCare = null,
    SafeInputCampaignDetailResponse? InputCampaign = null,
    SafeOutputContractDetailResponse? OutputContract = null,
    SafeSupplementaryRequestDetailResponse? SupplementaryRequest = null,
    SafeSeasonProductionSummaryDetailResponse? SeasonProductionSummary = null,
    SafeContractAllocationDetailResponse? ContractAllocation = null,
    SafeSupplyRequestDetailResponse? OrchardSupplyRequest = null,
    SafeDeliveryLotDetailResponse? DeliveryLot = null,
    SafeProtocolDetailResponse? VarietyLifecycle = null,
    SafeProtocolExceptionDetailResponse? ProtocolException = null,
    SafeProtocolCareObligationDetailResponse? ProtocolCareObligation = null,
    SafeOutputCommitmentDetailResponse? OutputCommitment = null);

public sealed record SafeProtocolDetailResponse(
    Guid Id, Guid VarietyId, string ProtocolCode, string ProtocolName, int Version,
    string Status, DateOnly EffectiveDate, string StandardCode, string StandardVersion,
    string? TechnicalReference, string? ChangeSummary);

public sealed record SafeProtocolExceptionDetailResponse(
    Guid Id, Guid CropSeasonId, string SeasonName, Guid MemberOrchardId, string OrchardName,
    Guid CareActionId, string CareType, string BaselineRuleSnapshot, string OriginalRule,
    string AdjustedRule, string Reason, DateOnly EffectiveDate, string ApprovalStatus,
    string AdjustmentStatus, string? ReviewerCredentialRef, string? ReviewDecisionNote,
    DateTimeOffset? ReviewedAt);

public sealed record SafeProtocolCareObligationDetailResponse(
    Guid Id, Guid CropSeasonId, string SeasonName, Guid MemberOrchardId, string OrchardName,
    Guid? VarietyLifecycleId, string CareType, string? VietGapCriterionCode,
    string StageName, string EnforcementLevel, DateOnly DueWindowStart,
    DateOnly DueWindowEnd, string ComplianceStatus, int OccurrenceNumber);

public sealed record SafeSupplyRequestDetailResponse(Guid Id, string RequestCode, string Status, DateOnly? PublishedDate);

public sealed record SafeDeliveryLotDetailResponse(Guid Id, Guid MemberOrchardId, Guid SupplyRequestItemId, string LotCode,
    decimal DeliveredQuantity, decimal? AcceptedQuantity, decimal? RejectedQuantity, string Status);

public sealed record SafeContractAllocationDetailResponse(Guid Id, Guid MemberOrchardId, Guid SupplyRequestItemId,
    decimal AllocatedQuantity, DateOnly AllocationDate);

public sealed record SafeCareTaskDetailResponse(
    Guid Id,
    string TaskName,
    DateOnly? ExecutionDate,
    string Status,
    string? Priority,
    decimal? TotalLaborCost,
    int MaterialsCount,
    string? WorkInstructions,
    string? TargetScope,
    Guid? TargetZoneId,
    Guid? TargetRowId,
    Guid? TargetPlantId,
    int TargetPlantsCount,
    IReadOnlyList<Guid> TargetPlantIds,
    IReadOnlyList<SafeTaskResourceDetailResponse> Materials,
    int DetailCollectionLimit);

public sealed record SafeTaskResourceDetailResponse(
    Guid Id,
    Guid InventoryItemId,
    string ItemName,
    decimal PlannedQuantity,
    decimal ReservedQuantity,
    decimal? ActualQuantityUsed,
    decimal? ReturnedQuantity,
    decimal? DamagedQuantity,
    decimal? LostQuantity);

public sealed record SafeCropSeasonDetailResponse(
    Guid Id,
    string SeasonName,
    string Status,
    DateOnly StartDate,
    DateOnly? EndDate,
    Guid ZoneId,
    string? ZoneName,
    decimal TotalActualYieldKg = 0m,
    decimal TotalRecordedRevenue = 0m,
    decimal TotalVerifiedConsumableCost = 0m,
    bool HasUnknownCost = false,
    decimal TotalRecordedLaborCost = 0m,
    int UnrecordedLaborTasksCount = 0,
    bool HasUnrecordedLaborCost = false,
    decimal TotalDirectExpenses = 0m,
    decimal? EstimatedOperationalCost = null,
    decimal? EstimatedMargin = null,
    string? CostAttributionStatus = null);

public sealed record SafeFindingDetailResponse(
    Guid Id,
    string Description,
    string Status,
    DateOnly ObservationDate,
    string? AffectedScope,
    string? Notes);

public sealed record SafeInventoryItemDetailResponse(
    Guid Id,
    string ItemName,
    string ItemType,
    decimal OnHandQuantity,
    decimal ReservedQuantity,
    decimal AvailableQuantity,
    string? UnitName);

public sealed record SafeExpectedCareDetailResponse(
    Guid Id,
    string CareType,
    DateOnly ExpectedDate,
    string? StageName,
    Guid CropSeasonId,
    string EnforcementLevel,
    DateOnly DueWindowStart,
    DateOnly DueWindowEnd,
    string ComplianceStatus,
    int OccurrenceNumber,
    Guid? LinkedCareTaskId,
    string? LinkedCareTaskStatus);

public sealed record SafeInputCampaignDetailResponse(
    Guid Id,
    string CampaignName,
    string Status,
    DateOnly? StartDate,
    DateOnly? EndDate,
    int ItemsCount,
    IReadOnlyList<SafeCampaignItemDetailResponse>? Items = null);

public sealed record SafeCampaignItemDetailResponse(
    Guid CampaignItemId,
    string ProductName,
    string UnitName,
    decimal RequestedQuantity,
    decimal AllocatedQuantity,
    decimal PurchasedQuantity,
    decimal SupplierReceivedQuantity,
    decimal HandedOverQuantity,
    decimal ConfirmedReceivedQuantity);

public sealed record SafeOutputContractDetailResponse(
    Guid Id,
    string ContractCode,
    string Status,
    DateOnly DeliveryDeadline,
    ContractProgressResponse Progress);

public sealed record SafeOutputCommitmentDetailResponse(
    Guid Id,
    Guid MemberOrchardId,
    Guid SupplyRequestItemId,
    Guid ContractItemId,
    Guid UnitId,
    decimal CommittedQuantity,
    DateOnly CommitmentDate,
    DateTimeOffset? DeletedAt);

public sealed record SafeSupplementaryRequestDetailResponse(
    Guid Id,
    string RequestCode,
    string Status,
    decimal AdditionalQuantity,
    string? Reason,
    Guid MemberOrchardId);

public sealed record SafeSeasonProductionSummaryDetailResponse(
    Guid Id,
    Guid CropSeasonId,
    string SeasonName,
    decimal TotalYieldKg,
    DateTimeOffset PublishedAt);
