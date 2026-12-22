using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CropSeasons.Contracts;

/// <summary>
/// Internal production results of one crop season; private to the orchard owner, provisional until the season is closed.
/// </summary>
public sealed record CropSeasonProductionResultsResponse(
    Guid CropSeasonId,
    string SeasonName,
    Guid ZoneId,
    string ZoneName,
    Guid VarietyId,
    string VarietyName,
    CropSeasonStatus Status,
    DateOnly StartDate,
    DateOnly? EndDate,
    DateOnly AsOfDate,
    bool IsProvisional,
    bool HasHarvest,
    CropSeasonYieldResultsResponse Yield,
    CropSeasonFinancialResultsResponse Financials,
    ToolPurchaseSpendingResponse ToolPurchaseSpending);

public sealed record CropSeasonYieldResultsResponse(
    int HarvestRecordCount,
    decimal TotalYieldKg,
    decimal GradedQuantityKg,
    decimal EstimatedDiscardedQuantityKg,
    decimal UngradedQuantityKg,
    IReadOnlyList<CropSeasonGradeYieldResponse> Grades);

public sealed record CropSeasonGradeYieldResponse(
    Guid HarvestGradeId,
    string GradeName,
    int GradeOrder,
    HarvestGradeStatus GradeStatus,
    decimal QuantityKg,
    decimal PercentageOfTotalYield);

/// <summary>
/// EstimatedMargin = RecordedRevenue − EstimatedOperationalCost; an operational estimate, not accounting profit; both null while some cost is unknown.
/// </summary>
public sealed record CropSeasonFinancialResultsResponse(
    decimal RecordedRevenue,
    int RevenueTransactionCount,
    decimal VerifiedConsumableCost,
    bool HasUnknownConsumableCost,
    decimal RecordedLaborCost,
    int UnrecordedLaborTaskCount,
    bool HasUnrecordedLaborCost,
    decimal DirectExpenses,
    bool HasInconsistentCostAttribution,
    decimal? EstimatedOperationalCost,
    decimal? EstimatedMargin);

/// <summary>
/// Orchard tool purchases in the period, shown separately and never added to the operational cost.
/// </summary>
public sealed record ToolPurchaseSpendingResponse(
    DateOnly PeriodFrom,
    DateOnly PeriodTo,
    int PurchaseCount,
    decimal? Amount,
    bool HasUnknownAmount);
