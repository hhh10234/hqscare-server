namespace HQSCare.Application.Features.CropSeasons.Contracts;

public sealed record CropSeasonComparisonResponse(
    Guid ZoneId,
    string ZoneName,
    Guid OrchardId,
    string OrchardName,
    IReadOnlyList<CropSeasonComparisonItemResponse> Seasons);

public sealed record CropSeasonComparisonItemResponse(
    Guid CropSeasonId,
    string SeasonName,
    DateOnly StartDate,
    DateOnly? EndDate,
    string Status,
    string Variety,
    CropSeasonYieldComparisonResponse YieldMetrics,
    CropSeasonFinancialComparisonResponse FinancialMetrics);

public sealed record CropSeasonYieldComparisonResponse(
    decimal TotalActualYieldKg,
    IReadOnlyList<CropSeasonGradeDistributionResponse> GradeDistributions);

public sealed record CropSeasonGradeDistributionResponse(
    Guid GradeId,
    string GradeName,
    decimal TotalKg,
    decimal Percentage);

public sealed record CropSeasonFinancialComparisonResponse(
    decimal TotalRecordedRevenue,
    decimal TotalVerifiedConsumableCost,
    bool HasUnknownCost,
    decimal TotalRecordedLaborCost,
    int UnrecordedLaborTasksCount,
    bool HasUnrecordedLaborCost,
    decimal TotalDirectExpenses,
    decimal? EstimatedOperationalCost,
    decimal? EstimatedMargin,
    string ToolPurchaseSpendingAttribution = "NotAttributed",
    decimal? ToolPurchaseSpending = null,
    string CostAttributionStatus = "Attributed",
    bool HasInconsistentAttribution = false);
