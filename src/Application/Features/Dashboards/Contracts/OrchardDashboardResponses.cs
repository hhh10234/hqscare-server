namespace HQSCare.Application.Features.Dashboards.Contracts;

public sealed record BoundedIndicatorSectionResponse<T>(
    int TotalCount,
    IReadOnlyList<T> Items);

public sealed record OrchardOperationalDashboardResponse(
    Guid OrchardId,
    string OrchardName,
    DateOnly AsOfDate,
    OrchardFinancialKpiResponse FinancialKpis,
    IReadOnlyList<ActiveStageSummaryResponse> ActiveStages,
    BoundedIndicatorSectionResponse<CurrentSeasonZoneSummaryResponse> CurrentSeasons,
    BoundedIndicatorSectionResponse<OrchardTaskSummaryResponse> TodayWork,
    BoundedIndicatorSectionResponse<OrchardTaskSummaryResponse> UpcomingWork,
    BoundedIndicatorSectionResponse<OrchardTaskSummaryResponse> OverdueWork,
    BoundedIndicatorSectionResponse<OrchardExpectedCareSummaryResponse> DueCare,
    BoundedIndicatorSectionResponse<OrchardExpectedCareSummaryResponse> OverdueCare,
    BoundedIndicatorSectionResponse<OrchardTaskSummaryResponse> PendingVerification,
    BoundedIndicatorSectionResponse<OrchardFindingSummaryResponse> UnresolvedFindings,
    BoundedIndicatorSectionResponse<OrchardInventoryShortageSummaryResponse> InventoryShortages);

public sealed record CurrentSeasonZoneSummaryResponse(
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

public sealed record OrchardFinancialKpiResponse(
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

public sealed record ActiveStageSummaryResponse(
    Guid CropSeasonId,
    string SeasonName,
    Guid ZoneId,
    string ZoneName,
    Guid StageId,
    string StageName,
    DateOnly StartDate,
    DateOnly? ExpectedEndDate);

public sealed record OrchardTaskSummaryResponse(
    Guid Id,
    string TaskName,
    DateOnly ExecutionDate,
    string Status,
    string? Priority,
    Guid? ZoneId,
    string? ZoneName,
    Guid? CropSeasonId);

public sealed record OrchardExpectedCareSummaryResponse(
    Guid Id,
    string CareType,
    DateOnly ExpectedDate,
    string? StageName,
    Guid CropSeasonId,
    string SeasonName,
    string EnforcementLevel,
    DateOnly DueWindowStart,
    DateOnly DueWindowEnd,
    string ComplianceStatus,
    int OccurrenceNumber,
    Guid? LinkedCareTaskId,
    string? LinkedCareTaskStatus);

public sealed record OrchardFindingSummaryResponse(
    Guid Id,
    string Description,
    string Status,
    DateOnly ObservationDate,
    string? AffectedScope,
    Guid? ZoneId);

public sealed record OrchardInventoryShortageSummaryResponse(
    Guid Id,
    string ItemName,
    string ItemType,
    decimal OnHandQuantity,
    decimal ReservedQuantity,
    decimal AvailableQuantity,
    bool HasNegativeOnHand,
    string? UnitName);

public sealed record OrchardIndicatorItemResponse(
    string Indicator,
    Guid Id,
    string Title,
    string Status,
    DateOnly? Date,
    string? Subtitle,
    string? AdditionalInfo,
    CurrentSeasonZoneSummaryResponse? SeasonMetrics = null,
    OrchardExpectedCareSummaryResponse? ExpectedCare = null);
