namespace HQSCare.Application.Features.Dashboards.Common.DTOs;

public sealed record SafeRecordDetailDto(
    string RecordType,
    Guid RecordId,
    string Title,
    string Status,
    SafeCareTaskDetailDto? CareTask = null,
    SafeCropSeasonDetailDto? CropSeason = null,
    SafeFindingDetailDto? Finding = null,
    SafeInventoryItemDetailDto? InventoryItem = null,
    SafeExpectedCareDetailDto? ExpectedCare = null,
    SafeInputCampaignDetailDto? InputCampaign = null,
    SafeOutputContractDetailDto? OutputContract = null,
    SafeSupplementaryRequestDetailDto? SupplementaryRequest = null,
    SafeSeasonProductionSummaryDetailDto? SeasonProductionSummary = null,
    SafeContractAllocationDetailDto? ContractAllocation = null,
    SafeSupplyRequestDetailDto? OrchardSupplyRequest = null,
    SafeDeliveryLotDetailDto? DeliveryLot = null);

public sealed record SafeSupplyRequestDetailDto(Guid Id, string RequestCode, string Status, DateOnly? PublishedDate);
public sealed record SafeDeliveryLotDetailDto(Guid Id, Guid MemberOrchardId, Guid SupplyRequestItemId, string LotCode,
    decimal DeliveredQuantity, decimal? AcceptedQuantity, decimal? RejectedQuantity, string Status);

public sealed record SafeContractAllocationDetailDto(Guid Id, Guid MemberOrchardId, Guid SupplyRequestItemId,
    decimal AllocatedQuantity, DateOnly AllocationDate);

public sealed record SafeCareTaskDetailDto(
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
    IReadOnlyList<SafeTaskResourceDetailDto> Materials,
    int DetailCollectionLimit);

public sealed record SafeTaskResourceDetailDto(
    Guid Id,
    Guid InventoryItemId,
    string ItemName,
    decimal PlannedQuantity,
    decimal ReservedQuantity,
    decimal? ActualQuantityUsed,
    decimal? ReturnedQuantity,
    decimal? DamagedQuantity,
    decimal? LostQuantity);

public sealed record SafeCropSeasonDetailDto(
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

public sealed record SafeFindingDetailDto(
    Guid Id,
    string Description,
    string Status,
    DateOnly ObservationDate,
    string? AffectedScope,
    string? Notes);

public sealed record SafeInventoryItemDetailDto(
    Guid Id,
    string ItemName,
    string ItemType,
    decimal OnHandQuantity,
    decimal ReservedQuantity,
    decimal AvailableQuantity,
    string? UnitName);

public sealed record SafeExpectedCareDetailDto(
    Guid Id,
    string CareType,
    DateOnly ExpectedDate,
    string? StageName,
    Guid CropSeasonId);

public sealed record SafeInputCampaignDetailDto(
    Guid Id,
    string CampaignName,
    string Status,
    DateOnly? StartDate,
    DateOnly? EndDate,
    int ItemsCount,
    IReadOnlyList<SafeCampaignItemDetailDto>? Items = null);

public sealed record SafeCampaignItemDetailDto(
    Guid CampaignItemId,
    string ProductName,
    string UnitName,
    decimal RequestedQuantity,
    decimal AllocatedQuantity,
    decimal PurchasedQuantity,
    decimal SupplierReceivedQuantity,
    decimal HandedOverQuantity,
    decimal ConfirmedReceivedQuantity);

public sealed record SafeOutputContractDetailDto(
    Guid Id,
    string ContractCode,
    string Status,
    DateOnly DeliveryDeadline,
    decimal TotalQuantity,
    decimal AcceptedQuantity);

public sealed record SafeSupplementaryRequestDetailDto(
    Guid Id,
    string RequestCode,
    string Status,
    decimal AdditionalQuantity,
    string? Reason,
    Guid MemberOrchardId);

public sealed record SafeSeasonProductionSummaryDetailDto(
    Guid Id,
    Guid CropSeasonId,
    string SeasonName,
    decimal TotalYieldKg,
    DateTimeOffset PublishedAt,
    IReadOnlyList<SafeProductionSummaryGradeItemDto> Grades);

public sealed record SafeProductionSummaryGradeItemDto(
    Guid HarvestGradeId,
    string GradeName,
    decimal QuantityKg,
    decimal Percentage);
