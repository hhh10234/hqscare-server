using HQSCare.Application.Common.Models;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OperationalCostSummaries.DTOs;

public sealed record OperationalCostSummaryDto(
    CostSummaryScope Scope,
    Guid? TargetId,
    DateOnly FromDate,
    DateOnly ToDate,
    bool HasCostData,
    CostBreakdownDto Allocated,
    CostBreakdownDto? Unallocated,
    IReadOnlyList<CategoryAmountDto> DirectExpensesByCategory,
    decimal? ToolPurchaseSpending,
    int ToolPurchaseCount,
    bool HasUnknownToolPurchaseAmount,
    PaginatedList<CostSummaryRowDto> Rows);

public sealed record CostBreakdownDto(
    decimal ConsumableCost,
    decimal LaborCost,
    decimal DirectExpenses,
    decimal? EstimatedOperationalCost,
    int TaskCount,
    int UnrecordedLaborTaskCount,
    bool HasUnknownConsumableCost,
    bool HasUnrecordedLaborCost,
    bool HasInconsistentAttribution);

public sealed record CostSummaryRowDto(
    Guid TargetId,
    CareTaskType? TaskType,
    CareTaskStatus? TaskStatus,
    DateOnly? ExecutionDate,
    Guid? ZoneId,
    string? ZoneCode,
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

public sealed record CategoryAmountDto(ExpenseCategory Category, decimal Amount);
