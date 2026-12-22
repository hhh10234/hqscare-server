using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OperationalCostSummaries.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OperationalCostSummaries.Contracts;

public sealed record OperationalCostSummaryResponse(
    CostSummaryScope Scope,
    Guid? TargetId,
    DateOnly FromDate,
    DateOnly ToDate,
    bool HasCostData,
    CostBreakdownResponse Allocated,
    CostBreakdownResponse? Unallocated,
    IReadOnlyList<CategoryAmountResponse> DirectExpensesByCategory,
    decimal? ToolPurchaseSpending,
    int ToolPurchaseCount,
    bool HasUnknownToolPurchaseAmount,
    PaginatedList<CostSummaryRowResponse> Rows);

public sealed record CostBreakdownResponse(
    decimal ConsumableCost,
    decimal LaborCost,
    decimal DirectExpenses,
    decimal? EstimatedOperationalCost,
    int TaskCount,
    int UnrecordedLaborTaskCount,
    bool HasUnknownConsumableCost,
    bool HasUnrecordedLaborCost,
    bool HasInconsistentAttribution);

public sealed record CostSummaryRowResponse(
    Guid TargetId,
    CareTaskType? TaskType,
    CareTaskStatus? TaskStatus,
    DateOnly? ExecutionDate,
    Guid? ZoneId,
    string? ZoneName,
    Guid? CropSeasonId,
    string? CropSeasonName,
    HQSCare.Domain.Enums.CropSeasonStatus? CropSeasonStatus,
    DateOnly? StartDate,
    DateOnly? EndDate,
    decimal ConsumableCost,
    decimal LaborCost,
    decimal DirectExpenses,
    decimal? EstimatedOperationalCost,
    int TaskCount,
    int UnrecordedLaborTaskCount,
    bool HasUnknownConsumableCost,
    bool HasUnrecordedLaborCost,
    bool HasInconsistentAttribution);

public sealed record CategoryAmountResponse(ExpenseCategory Category, decimal Amount);
