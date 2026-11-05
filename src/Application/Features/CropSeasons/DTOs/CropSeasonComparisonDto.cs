namespace HQSCare.Application.Features.CropSeasons.DTOs;

public sealed record CropSeasonComparisonDto(
    Guid ZoneId,
    string ZoneName,
    Guid OrchardId,
    string OrchardName,
    IReadOnlyList<CropSeasonComparisonItemDto> Seasons);

public sealed record CropSeasonComparisonItemDto(
    Guid CropSeasonId,
    string SeasonName,
    DateOnly StartDate,
    DateOnly? EndDate,
    string Status,
    string Variety,
    CropSeasonYieldComparisonDto YieldMetrics,
    CropSeasonFinancialComparisonDto FinancialMetrics);

public sealed record CropSeasonYieldComparisonDto(
    decimal TotalActualYieldKg,
    decimal TotalGradeAKg,
    decimal TotalGradeBKg,
    decimal TotalGradeCKg,
    decimal TotalRejectedKg,
    IReadOnlyList<CropSeasonGradeDistributionDto> GradeDistributions);

public sealed record CropSeasonGradeDistributionDto(
    Guid GradeId,
    string GradeName,
    decimal TotalKg,
    decimal Percentage);

public sealed record CropSeasonFinancialComparisonDto(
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
