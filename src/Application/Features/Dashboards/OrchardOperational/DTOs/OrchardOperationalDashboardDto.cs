namespace HQSCare.Application.Features.Dashboards.OrchardOperational.DTOs;

public sealed record OrchardOperationalDashboardDto(
    Guid OrchardId,
    string OrchardName,
    DateOnly AsOfDate,
    OrchardFinancialKpiDto FinancialKpis,
    IReadOnlyList<ActiveStageSummaryDto> ActiveStages,
    BoundedIndicatorSectionDto<CurrentSeasonZoneSummaryDto> CurrentSeasons,
    BoundedIndicatorSectionDto<OrchardTaskSummaryDto> TodayWork,
    BoundedIndicatorSectionDto<OrchardTaskSummaryDto> UpcomingWork,
    BoundedIndicatorSectionDto<OrchardTaskSummaryDto> OverdueWork,
    BoundedIndicatorSectionDto<OrchardExpectedCareSummaryDto> DueCare,
    BoundedIndicatorSectionDto<OrchardExpectedCareSummaryDto> OverdueCare,
    BoundedIndicatorSectionDto<OrchardTaskSummaryDto> PendingVerification,
    BoundedIndicatorSectionDto<OrchardFindingSummaryDto> UnresolvedFindings,
    BoundedIndicatorSectionDto<OrchardInventoryShortageSummaryDto> InventoryShortages);

public sealed record CurrentSeasonZoneSummaryDto(
    Guid CropSeasonId,
    string SeasonName,
    Guid ZoneId,
    string ZoneName,
    DateOnly StartDate,
    DateOnly? EndDate,
    string Status,
    string? CurrentStageName,
    decimal TotalActualYieldKg,
    decimal TotalRecordedRevenue,
    decimal TotalVerifiedConsumableCost,
    bool HasUnknownCost,
    decimal TotalRecordedLaborCost,
    int UnrecordedLaborTasksCount,
    bool HasUnrecordedLaborCost,
    decimal TotalDirectExpenses,
    decimal? EstimatedOperationalCost,
    decimal? EstimatedMargin,
    string CostAttributionStatus);

public sealed record OrchardFinancialKpiDto(
    decimal TotalRecordedRevenue,
    decimal TotalVerifiedConsumableCost,
    bool HasUnknownCost,
    decimal TotalRecordedLaborCost,
    int UnrecordedLaborTasksCount,
    bool HasUnrecordedLaborCost,
    decimal TotalDirectExpenses,
    decimal? EstimatedOperationalCost,
    decimal? EstimatedMargin,
    decimal? OrchardToolPurchaseSpending,
    bool HasUnknownToolPurchaseSpending = false,
    string? CostAttributionStatus = null);

public sealed record BoundedIndicatorSectionDto<T>(
    int TotalCount,
    IReadOnlyList<T> Items);

public sealed record ActiveStageSummaryDto(
    Guid CropSeasonId,
    string SeasonName,
    Guid ZoneId,
    string ZoneName,
    Guid StageId,
    string StageName,
    DateOnly StartDate,
    DateOnly? ExpectedEndDate);

public sealed record OrchardTaskSummaryDto(
    Guid Id,
    string TaskName,
    DateOnly ExecutionDate,
    string Status,
    string? Priority,
    Guid? ZoneId,
    string? ZoneName,
    Guid? CropSeasonId);

public sealed record OrchardExpectedCareSummaryDto(
    Guid Id,
    string CareType,
    DateOnly ExpectedDate,
    string? StageName,
    Guid CropSeasonId,
    string SeasonName);

public sealed record OrchardFindingSummaryDto(
    Guid Id,
    string Description,
    string Status,
    DateOnly ObservationDate,
    string? AffectedScope,
    Guid? ZoneId);

public sealed record OrchardInventoryShortageSummaryDto(
    Guid Id,
    string ItemName,
    string ItemType,
    decimal OnHandQuantity,
    decimal ReservedQuantity,
    decimal AvailableQuantity,
    bool HasNegativeOnHand,
    string? UnitName);

public sealed record OrchardIndicatorItemDto(
    string Indicator,
    Guid Id,
    string Title,
    string Status,
    DateOnly? Date,
    string? Subtitle,
    string? AdditionalInfo,
    CurrentSeasonZoneSummaryDto? SeasonMetrics = null);
