using System.Linq.Expressions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.OperationalCostSummaries;
using HQSCare.Application.Features.OperationalCostSummaries.DTOs;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class OperationalCostSummaryQueries(ApplicationDbContext context) : IOperationalCostSummaryQueries
{
    private sealed class TaskLine
    {
        public Guid TaskId { get; init; }
        public Guid? ZoneId { get; init; }
        public Guid? SeasonId { get; init; }
        public CareTaskStatus Status { get; init; }
        public DateOnly ExecutionDate { get; init; }
        public decimal? LaborCost { get; init; }
    }

    private sealed class ExpenseLine
    {
        public decimal Amount { get; init; }
        public ExpenseCategory Category { get; init; }
        public Guid? LinkedTaskId { get; init; }      // RelatedCareTaskId
        public Guid? LinkedZoneId { get; init; }      // RelatedZoneId
        public Guid? LinkedSeasonId { get; init; }    // RelatedCropSeasonId
        public Guid? TaskZoneId { get; init; }        // Zone from linked task
        public Guid? TaskSeasonId { get; init; }      // CropSeasonId from linked task
        public Guid? SeasonZoneId { get; init; }      // ZoneId from linked crop season
    }

    private sealed class ResourceLine
    {
        public Guid TaskId { get; init; }
        public Guid? ZoneId { get; init; }
        public Guid? SeasonId { get; init; }
        public decimal KnownCost { get; init; }
        public int UnknownCount { get; init; }
    }

    private sealed class RowLabel
    {
        public Guid TargetId { get; init; }
        public CareTaskType? TaskType { get; init; }
        public CareTaskStatus? TaskStatus { get; init; }
        public DateOnly? ExecutionDate { get; init; }
        public Guid? ZoneId { get; init; }
        public string? ZoneCode { get; init; }
        public string? ZoneName { get; init; }
        public Guid? CropSeasonId { get; init; }
        public string? CropSeasonName { get; init; }
        public CropSeasonStatus? CropSeasonStatus { get; init; }
        public DateOnly? StartDate { get; init; }
        public DateOnly? EndDate { get; init; }
    }

    private sealed class InconsistentExpenseLine
    {
        public Guid? LinkedTaskId { get; init; }
        public Guid? LinkedZoneId { get; init; }
        public Guid? LinkedSeasonId { get; init; }
        public Guid? TaskZoneId { get; init; }
        public Guid? TaskSeasonId { get; init; }
        public Guid? SeasonZoneId { get; init; }
    }

    private static readonly Expression<Func<ExpenseLine, bool>> IsConsistent = e =>
        (e.LinkedSeasonId == null || e.TaskSeasonId == null || e.LinkedSeasonId == e.TaskSeasonId)
        && (e.LinkedZoneId == null || e.TaskZoneId == null || e.LinkedZoneId == e.TaskZoneId)
        && (e.LinkedZoneId == null || e.SeasonZoneId == null || e.LinkedZoneId == e.SeasonZoneId)
        && (e.TaskZoneId == null || e.SeasonZoneId == null || e.TaskZoneId == e.SeasonZoneId);

    private static readonly Expression<Func<ExpenseLine, bool>> IsInconsistent = e =>
        (e.LinkedSeasonId != null && e.TaskSeasonId != null && e.LinkedSeasonId != e.TaskSeasonId)
        || (e.LinkedZoneId != null && e.TaskZoneId != null && e.LinkedZoneId != e.TaskZoneId)
        || (e.LinkedZoneId != null && e.SeasonZoneId != null && e.LinkedZoneId != e.SeasonZoneId)
        || (e.TaskZoneId != null && e.SeasonZoneId != null && e.TaskZoneId != e.SeasonZoneId);

    private static Expression<Func<TaskLine, Guid?>> GetTaskLineKeySelector(CostSummaryScope scope) =>
        scope switch
        {
            CostSummaryScope.Task => x => (Guid?)x.TaskId,
            CostSummaryScope.Zone => x => x.ZoneId,
            CostSummaryScope.CropSeason => x => x.SeasonId,
            _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null)
        };

    private static Expression<Func<ResourceLine, Guid?>> GetResourceLineKeySelector(CostSummaryScope scope) =>
        scope switch
        {
            CostSummaryScope.Task => x => (Guid?)x.TaskId,
            CostSummaryScope.Zone => x => x.ZoneId,
            CostSummaryScope.CropSeason => x => x.SeasonId,
            _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null)
        };

    private static Expression<Func<ExpenseLine, Guid?>> GetExpenseLineKeySelector(CostSummaryScope scope) =>
        scope switch
        {
            CostSummaryScope.Task => x => x.LinkedTaskId,
            CostSummaryScope.Zone => x => x.LinkedZoneId ?? x.TaskZoneId ?? x.SeasonZoneId,
            CostSummaryScope.CropSeason => x => x.LinkedSeasonId ?? x.TaskSeasonId,
            _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null)
        };

    public Task<bool> CareTaskBelongsToOrchardAsync(Guid orchardId, Guid careTaskId, CancellationToken ct = default)
        => context.CareTasks.AsNoTracking().AnyAsync(t => t.Id == careTaskId && t.MemberOrchardId == orchardId, ct);

    public Task<bool> CropSeasonBelongsToOrchardAsync(Guid orchardId, Guid cropSeasonId, CancellationToken ct = default)
        => context.CropSeasons.AsNoTracking().AnyAsync(s => s.Id == cropSeasonId && s.Zone!.MemberOrchardId == orchardId, ct);

    public async Task<OperationalCostSummaryDto> GetAsync(
        Guid orchardId,
        CostSummaryScope scope,
        DateOnly fromDate,
        DateOnly toDate,
        Guid? targetId,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
        var offset = ((long)pageNumber - 1) * pageSize;
        if (offset > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page offset exceeds the supported range.");
        }

        var periodTasks = PeriodTaskLines(orchardId, fromDate, toDate);
        var periodExpenses = PeriodExpenseLines(orchardId, fromDate, toDate);

        // Q1: Query paginated entity rows according to scope and period cost existence
        int totalRowCount;
        List<RowLabel> pageLabels;

        switch (scope)
        {
            case CostSummaryScope.Task:
                {
                    var query = context.CareTasks.AsNoTracking()
                        .Where(t => t.MemberOrchardId == orchardId
                                    && (periodTasks.Any(p => p.TaskId == t.Id) || periodExpenses.Any(e => e.LinkedTaskId == t.Id)));

                    if (targetId.HasValue)
                    {
                        query = query.Where(t => t.Id == targetId.Value);
                    }

                    totalRowCount = await query.CountAsync(ct);
                    pageLabels = totalRowCount == 0 || offset >= totalRowCount
                        ? []
                        : await query
                            .OrderByDescending(t => t.ExecutionDate)
                            .ThenByDescending(t => t.Id)
                            .Skip((int)offset)
                            .Take(pageSize)
                            .Select(t => new RowLabel
                            {
                                TargetId = t.Id,
                                TaskType = t.TaskType,
                                TaskStatus = t.Status,
                                ExecutionDate = t.ExecutionDate,
                                ZoneId = t.TargetZoneId != null ? t.TargetZoneId
                                    : t.TargetRowId != null ? (Guid?)t.TargetRow!.ZoneId
                                    : t.TargetPlantId != null ? (Guid?)t.TargetPlant!.PlantPosition!.PlantingRow!.ZoneId
                                    : null,
                                ZoneName = t.TargetZone != null ? t.TargetZone.ZoneName
                                    : t.TargetRow != null ? t.TargetRow.Zone!.ZoneName
                                    : t.TargetPlant != null ? t.TargetPlant.PlantPosition!.PlantingRow!.Zone!.ZoneName
                                    : null,
                                CropSeasonId = t.CropSeasonId,
                                CropSeasonName = t.CropSeason != null ? t.CropSeason.SeasonName : null,
                                ZoneCode = null,
                                CropSeasonStatus = null,
                                StartDate = null,
                                EndDate = null
                            })
                            .ToListAsync(ct);
                    break;
                }

            case CostSummaryScope.Zone:
                {
                    var query = context.Zones.AsNoTracking()
                        .Where(z => z.MemberOrchardId == orchardId
                                    && (periodTasks.Any(p => p.ZoneId == z.Id)
                                        || periodExpenses.Any(e => e.LinkedZoneId == z.Id || e.TaskZoneId == z.Id || e.SeasonZoneId == z.Id)));

                    if (targetId.HasValue)
                    {
                        query = query.Where(z => z.Id == targetId.Value);
                    }

                    totalRowCount = await query.CountAsync(ct);
                    pageLabels = totalRowCount == 0 || offset >= totalRowCount
                        ? []
                        : await query
                            .OrderBy(z => z.ZoneName)
                            .ThenBy(z => z.Id)
                            .Skip((int)offset)
                            .Take(pageSize)
                            .Select(z => new RowLabel
                            {
                                TargetId = z.Id,
                                TaskType = null,
                                TaskStatus = null,
                                ExecutionDate = null,
                                ZoneId = z.Id,
                                ZoneCode = EF.Property<string>(z, LegacyCatalogCodeConfiguration.ZoneCode),
                                ZoneName = z.ZoneName,
                                CropSeasonId = null,
                                CropSeasonName = null,
                                CropSeasonStatus = null,
                                StartDate = null,
                                EndDate = null
                            })
                            .ToListAsync(ct);
                    break;
                }

            case CostSummaryScope.CropSeason:
                {
                    var query = context.CropSeasons.AsNoTracking()
                        .Where(s => s.Zone!.MemberOrchardId == orchardId
                                    && (periodTasks.Any(p => p.SeasonId == s.Id)
                                        || periodExpenses.Any(e => e.LinkedSeasonId == s.Id || e.TaskSeasonId == s.Id)));

                    if (targetId.HasValue)
                    {
                        query = query.Where(s => s.Id == targetId.Value);
                    }

                    totalRowCount = await query.CountAsync(ct);
                    pageLabels = totalRowCount == 0 || offset >= totalRowCount
                        ? []
                        : await query
                            .OrderByDescending(s => s.StartDate)
                            .ThenByDescending(s => s.Id)
                            .Skip((int)offset)
                            .Take(pageSize)
                            .Select(s => new RowLabel
                            {
                                TargetId = s.Id,
                                TaskType = null,
                                TaskStatus = null,
                                ExecutionDate = null,
                                ZoneId = s.ZoneId,
                                ZoneCode = null,
                                ZoneName = s.Zone != null ? s.Zone.ZoneName : null,
                                CropSeasonId = s.Id,
                                CropSeasonName = s.SeasonName,
                                CropSeasonStatus = s.Status,
                                StartDate = s.StartDate,
                                EndDate = s.EndDate
                            })
                            .ToListAsync(ct);
                    break;
                }

            default:
                throw new ArgumentOutOfRangeException(nameof(scope), scope, null);
        }

        // Q2-Q4: Costs for entities present in the current page
        var pageIds = pageLabels.Select(l => l.TargetId).ToList();

        var pageTaskCosts = new Dictionary<Guid, (decimal LaborCost, int Unrecorded, int TaskCount)>();
        var pageResCosts = new Dictionary<Guid, (decimal KnownCost, int UnknownCount)>();
        var pageExpCosts = new Dictionary<Guid, decimal>();

        if (pageIds.Count > 0)
        {
            var taskQuery = PeriodTaskLines(orchardId, fromDate, toDate);
            var filteredTaskLines = scope switch
            {
                CostSummaryScope.Task => taskQuery.Where(x => pageIds.Contains(x.TaskId)),
                CostSummaryScope.Zone => taskQuery.Where(x => x.ZoneId != null && pageIds.Contains(x.ZoneId.Value)),
                CostSummaryScope.CropSeason => taskQuery.Where(x => x.SeasonId != null && pageIds.Contains(x.SeasonId.Value)),
                _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null)
            };

            var taskGrouped = await filteredTaskLines
                .GroupBy(GetTaskLineKeySelector(scope))
                .Select(g => new
                {
                    Key = g.Key!.Value,
                    LaborCost = g.Sum(x => x.LaborCost ?? 0m),
                    Unrecorded = g.Sum(x => x.LaborCost == null ? 1 : 0),
                    TaskCount = g.Count()
                })
                .ToListAsync(ct);

            foreach (var item in taskGrouped)
            {
                pageTaskCosts[item.Key] = (item.LaborCost, item.Unrecorded, item.TaskCount);
            }

            var resQuery = PeriodResourceLines(orchardId, fromDate, toDate);
            var filteredResLines = scope switch
            {
                CostSummaryScope.Task => resQuery.Where(x => pageIds.Contains(x.TaskId)),
                CostSummaryScope.Zone => resQuery.Where(x => x.ZoneId != null && pageIds.Contains(x.ZoneId.Value)),
                CostSummaryScope.CropSeason => resQuery.Where(x => x.SeasonId != null && pageIds.Contains(x.SeasonId.Value)),
                _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null)
            };

            var resGrouped = await filteredResLines
                .GroupBy(GetResourceLineKeySelector(scope))
                .Select(g => new
                {
                    Key = g.Key!.Value,
                    KnownCost = g.Sum(x => x.KnownCost),
                    UnknownCount = g.Sum(x => x.UnknownCount)
                })
                .ToListAsync(ct);

            foreach (var item in resGrouped)
            {
                pageResCosts[item.Key] = (item.KnownCost, item.UnknownCount);
            }

            var expQuery = PeriodExpenseLines(orchardId, fromDate, toDate).Where(IsConsistent);
            var filteredExpLines = scope switch
            {
                CostSummaryScope.Task => expQuery.Where(x => x.LinkedTaskId != null && pageIds.Contains(x.LinkedTaskId.Value)),
                CostSummaryScope.Zone => expQuery.Where(x => (x.LinkedZoneId ?? x.TaskZoneId ?? x.SeasonZoneId) != null
                                                             && pageIds.Contains((x.LinkedZoneId ?? x.TaskZoneId ?? x.SeasonZoneId)!.Value)),
                CostSummaryScope.CropSeason => expQuery.Where(x => (x.LinkedSeasonId ?? x.TaskSeasonId) != null
                                                                   && pageIds.Contains((x.LinkedSeasonId ?? x.TaskSeasonId)!.Value)),
                _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null)
            };

            var expGrouped = await filteredExpLines
                .GroupBy(GetExpenseLineKeySelector(scope))
                .Select(g => new
                {
                    Key = g.Key!.Value,
                    Amount = g.Sum(x => x.Amount)
                })
                .ToListAsync(ct);

            foreach (var item in expGrouped)
            {
                pageExpCosts[item.Key] = item.Amount;
            }
        }

        // Q5: Materialize inconsistent expenses in the period (if any legacy data exists) to detect attribution conflicts
        // Inconsistent expenses are excluded from all totals to avoid double-counting or corrupting estimates.
        var inconsistentExpenses = await PeriodExpenseLines(orchardId, fromDate, toDate)
            .Where(IsInconsistent)
            .Select(e => new InconsistentExpenseLine
            {
                LinkedTaskId = e.LinkedTaskId,
                LinkedZoneId = e.LinkedZoneId,
                LinkedSeasonId = e.LinkedSeasonId,
                TaskZoneId = e.TaskZoneId,
                TaskSeasonId = e.TaskSeasonId,
                SeasonZoneId = e.SeasonZoneId
            })
            .ToListAsync(ct);

        // Q6-Q8: Allocated and unallocated totals across the whole period (independent of pagination)
        CostBreakdownDto allocated;
        CostBreakdownDto? unallocated;
        IReadOnlyList<CategoryAmountDto> directExpensesByCategory;

        if (targetId.HasValue)
        {
            var target = targetId.Value;
            var targetTaskQuery = PeriodTaskLines(orchardId, fromDate, toDate);
            var filteredTargetTasks = scope switch
            {
                CostSummaryScope.Task => targetTaskQuery.Where(x => x.TaskId == target),
                CostSummaryScope.Zone => targetTaskQuery.Where(x => x.ZoneId == target),
                CostSummaryScope.CropSeason => targetTaskQuery.Where(x => x.SeasonId == target),
                _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null)
            };

            var taskTotal = await filteredTargetTasks
                .GroupBy(_ => true)
                .Select(g => new
                {
                    LaborCost = g.Sum(x => x.LaborCost ?? 0m),
                    Unrecorded = g.Sum(x => x.LaborCost == null ? 1 : 0),
                    TaskCount = g.Count()
                })
                .FirstOrDefaultAsync(ct);

            var targetResQuery = PeriodResourceLines(orchardId, fromDate, toDate);
            var filteredTargetRes = scope switch
            {
                CostSummaryScope.Task => targetResQuery.Where(x => x.TaskId == target),
                CostSummaryScope.Zone => targetResQuery.Where(x => x.ZoneId == target),
                CostSummaryScope.CropSeason => targetResQuery.Where(x => x.SeasonId == target),
                _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null)
            };

            var resTotal = await filteredTargetRes
                .GroupBy(_ => true)
                .Select(g => new
                {
                    KnownCost = g.Sum(x => x.KnownCost),
                    UnknownCount = g.Sum(x => x.UnknownCount)
                })
                .FirstOrDefaultAsync(ct);

            var targetExpQuery = PeriodExpenseLines(orchardId, fromDate, toDate).Where(IsConsistent);
            var filteredTargetExp = scope switch
            {
                CostSummaryScope.Task => targetExpQuery.Where(x => x.LinkedTaskId == target),
                CostSummaryScope.Zone => targetExpQuery.Where(x => (x.LinkedZoneId ?? x.TaskZoneId ?? x.SeasonZoneId) == target),
                CostSummaryScope.CropSeason => targetExpQuery.Where(x => (x.LinkedSeasonId ?? x.TaskSeasonId) == target),
                _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null)
            };

            var expTotals = await filteredTargetExp
                .GroupBy(x => x.Category)
                .Select(g => new
                {
                    Category = g.Key,
                    Amount = g.Sum(x => x.Amount)
                })
                .ToListAsync(ct);

            var categoryDict = expTotals.ToDictionary(x => x.Category, x => x.Amount);
            directExpensesByCategory =
            [
                new(ExpenseCategory.Transport, categoryDict.GetValueOrDefault(ExpenseCategory.Transport, 0m)),
                new(ExpenseCategory.ExternalService, categoryDict.GetValueOrDefault(ExpenseCategory.ExternalService, 0m)),
                new(ExpenseCategory.EquipmentRental, categoryDict.GetValueOrDefault(ExpenseCategory.EquipmentRental, 0m)),
                new(ExpenseCategory.Other, categoryDict.GetValueOrDefault(ExpenseCategory.Other, 0m))
            ];

            var allocatedInconsistent = inconsistentExpenses.Any(e => TouchesTarget(e, scope, target));
            allocated = BuildBreakdown(
                resTotal?.KnownCost ?? 0m,
                resTotal?.UnknownCount ?? 0,
                taskTotal?.LaborCost ?? 0m,
                taskTotal?.Unrecorded ?? 0,
                taskTotal?.TaskCount ?? 0,
                expTotals.Sum(x => x.Amount),
                allocatedInconsistent);

            unallocated = null;
        }
        else
        {
            var taskQuery = PeriodTaskLines(orchardId, fromDate, toDate);
            var taskSummaryQuery = scope switch
            {
                CostSummaryScope.Task => taskQuery
                    .GroupBy(_ => true)
                    .Select(g => new
                    {
                        Allocated = g.Key,
                        LaborCost = g.Sum(x => x.LaborCost ?? 0m),
                        Unrecorded = g.Sum(x => x.LaborCost == null ? 1 : 0),
                        TaskCount = g.Count()
                    }),
                CostSummaryScope.Zone => taskQuery
                    .GroupBy(x => x.ZoneId != null)
                    .Select(g => new
                    {
                        Allocated = g.Key,
                        LaborCost = g.Sum(x => x.LaborCost ?? 0m),
                        Unrecorded = g.Sum(x => x.LaborCost == null ? 1 : 0),
                        TaskCount = g.Count()
                    }),
                CostSummaryScope.CropSeason => taskQuery
                    .GroupBy(x => x.SeasonId != null)
                    .Select(g => new
                    {
                        Allocated = g.Key,
                        LaborCost = g.Sum(x => x.LaborCost ?? 0m),
                        Unrecorded = g.Sum(x => x.LaborCost == null ? 1 : 0),
                        TaskCount = g.Count()
                    }),
                _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null)
            };
            var taskTotals = await taskSummaryQuery.ToListAsync(ct);

            var resQuery = PeriodResourceLines(orchardId, fromDate, toDate);
            var resSummaryQuery = scope switch
            {
                CostSummaryScope.Task => resQuery
                    .GroupBy(_ => true)
                    .Select(g => new
                    {
                        Allocated = g.Key,
                        KnownCost = g.Sum(x => x.KnownCost),
                        UnknownCount = g.Sum(x => x.UnknownCount)
                    }),
                CostSummaryScope.Zone => resQuery
                    .GroupBy(x => x.ZoneId != null)
                    .Select(g => new
                    {
                        Allocated = g.Key,
                        KnownCost = g.Sum(x => x.KnownCost),
                        UnknownCount = g.Sum(x => x.UnknownCount)
                    }),
                CostSummaryScope.CropSeason => resQuery
                    .GroupBy(x => x.SeasonId != null)
                    .Select(g => new
                    {
                        Allocated = g.Key,
                        KnownCost = g.Sum(x => x.KnownCost),
                        UnknownCount = g.Sum(x => x.UnknownCount)
                    }),
                _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null)
            };
            var resTotals = await resSummaryQuery.ToListAsync(ct);

            var expQuery = PeriodExpenseLines(orchardId, fromDate, toDate).Where(IsConsistent);
            var expSummaryQuery = scope switch
            {
                CostSummaryScope.Task => expQuery
                    .GroupBy(x => new { Allocated = x.LinkedTaskId != null, x.Category })
                    .Select(g => new
                    {
                        g.Key.Allocated,
                        g.Key.Category,
                        Amount = g.Sum(x => x.Amount)
                    }),
                CostSummaryScope.Zone => expQuery
                    .GroupBy(x => new { Allocated = (x.LinkedZoneId ?? x.TaskZoneId ?? x.SeasonZoneId) != null, x.Category })
                    .Select(g => new
                    {
                        g.Key.Allocated,
                        g.Key.Category,
                        Amount = g.Sum(x => x.Amount)
                    }),
                CostSummaryScope.CropSeason => expQuery
                    .GroupBy(x => new { Allocated = (x.LinkedSeasonId ?? x.TaskSeasonId) != null, x.Category })
                    .Select(g => new
                    {
                        g.Key.Allocated,
                        g.Key.Category,
                        Amount = g.Sum(x => x.Amount)
                    }),
                _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null)
            };
            var expTotals = await expSummaryQuery.ToListAsync(ct);

            var categoryDict = expTotals
                .GroupBy(x => x.Category)
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Amount));

            directExpensesByCategory =
            [
                new(ExpenseCategory.Transport, categoryDict.GetValueOrDefault(ExpenseCategory.Transport, 0m)),
                new(ExpenseCategory.ExternalService, categoryDict.GetValueOrDefault(ExpenseCategory.ExternalService, 0m)),
                new(ExpenseCategory.EquipmentRental, categoryDict.GetValueOrDefault(ExpenseCategory.EquipmentRental, 0m)),
                new(ExpenseCategory.Other, categoryDict.GetValueOrDefault(ExpenseCategory.Other, 0m))
            ];

            var allocTask = taskTotals.FirstOrDefault(x => x.Allocated);
            var allocRes = resTotals.FirstOrDefault(x => x.Allocated);
            var allocExpAmount = expTotals.Where(x => x.Allocated).Sum(x => x.Amount);
            var allocatedInconsistent = inconsistentExpenses.Any(e => TouchesAnyTargetOfScope(e, scope));

            allocated = BuildBreakdown(
                allocRes?.KnownCost ?? 0m,
                allocRes?.UnknownCount ?? 0,
                allocTask?.LaborCost ?? 0m,
                allocTask?.Unrecorded ?? 0,
                allocTask?.TaskCount ?? 0,
                allocExpAmount,
                allocatedInconsistent);

            var unallocTask = taskTotals.FirstOrDefault(x => !x.Allocated);
            var unallocRes = resTotals.FirstOrDefault(x => !x.Allocated);
            var unallocExpAmount = expTotals.Where(x => !x.Allocated).Sum(x => x.Amount);
            var unallocatedInconsistent = inconsistentExpenses.Any(e => !TouchesAnyTargetOfScope(e, scope));

            unallocated = BuildBreakdown(
                unallocRes?.KnownCost ?? 0m,
                unallocRes?.UnknownCount ?? 0,
                unallocTask?.LaborCost ?? 0m,
                unallocTask?.Unrecorded ?? 0,
                unallocTask?.TaskCount ?? 0,
                unallocExpAmount,
                unallocatedInconsistent);
        }

        // Q9: Tool purchase spending across the period (GBR-99: tracked separately, never mixed into operational cost estimates)
        var fromUtc = VietnamTime.GetStartOfVietnamDay(fromDate);
        var toUtcExclusive = VietnamTime.GetStartOfVietnamDay(toDate.AddDays(1));

        var toolPurchaseResult = await context.InventoryMovements.AsNoTracking()
            .Where(m => m.InventoryItem!.MemberOrchardId == orchardId
                        && m.MovementType == MovementType.ToolPurchase
                        && m.MovementDate >= fromUtc && m.MovementDate < toUtcExclusive)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Count = g.Count(),
                Known = g.Sum(m => m.Amount ?? 0m),
                Unknown = g.Count(m => m.Amount == null)
            })
            .FirstOrDefaultAsync(ct);

        int toolPurchaseCount = toolPurchaseResult?.Count ?? 0;
        bool hasUnknownToolPurchaseAmount = (toolPurchaseResult?.Unknown ?? 0) > 0;
        decimal? toolPurchaseSpending = toolPurchaseResult != null
            ? (hasUnknownToolPurchaseAmount ? null : toolPurchaseResult.Known)
            : 0m;

        // Build result rows in memory
        var rows = new List<CostSummaryRowDto>(pageLabels.Count);
        foreach (var label in pageLabels)
        {
            pageTaskCosts.TryGetValue(label.TargetId, out var taskData);
            pageResCosts.TryGetValue(label.TargetId, out var resData);
            pageExpCosts.TryGetValue(label.TargetId, out var directExp);

            var rowInconsistent = inconsistentExpenses.Any(e => TouchesTarget(e, scope, label.TargetId));
            var breakdown = BuildBreakdown(
                resData.KnownCost,
                resData.UnknownCount,
                taskData.LaborCost,
                taskData.Unrecorded,
                taskData.TaskCount,
                directExp,
                rowInconsistent);

            rows.Add(new CostSummaryRowDto(
                label.TargetId,
                label.TaskType,
                label.TaskStatus,
                label.ExecutionDate,
                label.ZoneId,
                label.ZoneCode,
                label.ZoneName,
                label.CropSeasonId,
                label.CropSeasonName,
                label.CropSeasonStatus,
                label.StartDate,
                label.EndDate,
                breakdown.ConsumableCost,
                breakdown.LaborCost,
                breakdown.DirectExpenses,
                breakdown.EstimatedOperationalCost,
                breakdown.TaskCount,
                breakdown.UnrecordedLaborTaskCount,
                breakdown.HasUnknownConsumableCost,
                breakdown.HasUnrecordedLaborCost,
                breakdown.HasInconsistentAttribution));
        }

        var hasCostData = totalRowCount > 0
            || (unallocated is not null && (unallocated.TaskCount > 0 || unallocated.DirectExpenses > 0 || unallocated.HasInconsistentAttribution));

        return new OperationalCostSummaryDto(
            scope,
            targetId,
            fromDate,
            toDate,
            hasCostData,
            allocated,
            unallocated,
            directExpensesByCategory,
            toolPurchaseSpending,
            toolPurchaseCount,
            hasUnknownToolPurchaseAmount,
            new PaginatedList<CostSummaryRowDto>(rows, totalRowCount, pageNumber, pageSize));
    }

    private static CostBreakdownDto BuildBreakdown(
        decimal known,
        int unknownCount,
        decimal labor,
        int unrecorded,
        int taskCount,
        decimal direct,
        bool inconsistent)
    {
        var hasUnknown = unknownCount > 0;
        var hasUnrecorded = unrecorded > 0;
        var estimated = (hasUnknown || inconsistent) ? (decimal?)null : known + labor + direct;

        return new CostBreakdownDto(
            known,
            labor,
            direct,
            estimated,
            taskCount,
            unrecorded,
            hasUnknown,
            hasUnrecorded,
            inconsistent);
    }

    private static bool TouchesTarget(InconsistentExpenseLine e, CostSummaryScope scope, Guid targetId) =>
        scope switch
        {
            CostSummaryScope.Task => e.LinkedTaskId == targetId,
            CostSummaryScope.Zone => e.LinkedZoneId == targetId || e.TaskZoneId == targetId || e.SeasonZoneId == targetId,
            CostSummaryScope.CropSeason => e.LinkedSeasonId == targetId || e.TaskSeasonId == targetId,
            _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null)
        };

    private static bool TouchesAnyTargetOfScope(InconsistentExpenseLine e, CostSummaryScope scope) =>
        scope switch
        {
            CostSummaryScope.Task => e.LinkedTaskId != null,
            CostSummaryScope.Zone => e.LinkedZoneId != null || e.TaskZoneId != null || e.SeasonZoneId != null,
            CostSummaryScope.CropSeason => e.LinkedSeasonId != null || e.TaskSeasonId != null,
            _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null)
        };

    private IQueryable<TaskLine> AllTaskLines(Guid orchardId) =>
        context.CareTasks.AsNoTracking()
            .Where(t => t.MemberOrchardId == orchardId)
            .Select(t => new TaskLine
            {
                TaskId = t.Id,
                ZoneId = t.TargetZoneId != null ? t.TargetZoneId
                    : t.TargetRowId != null ? (Guid?)t.TargetRow!.ZoneId
                    : t.TargetPlantId != null ? (Guid?)t.TargetPlant!.PlantPosition!.PlantingRow!.ZoneId
                    : null,
                SeasonId = t.CropSeasonId,
                Status = t.Status,
                ExecutionDate = t.ExecutionDate,
                LaborCost = t.TotalLaborCost,
            });

    private IQueryable<TaskLine> PeriodTaskLines(Guid orchardId, DateOnly fromDate, DateOnly toDate) =>
        AllTaskLines(orchardId)
            .Where(x => (x.Status == CareTaskStatus.Completed || x.Status == CareTaskStatus.Verified)
                        && x.ExecutionDate >= fromDate && x.ExecutionDate <= toDate);

    // Actual material consumption is evaluated through TaskResources of Verified tasks with CostBasisAtPosting.
    // InventoryMovements of type Consumption are excluded because they represent the warehouse record of the exact same event.
    private IQueryable<ResourceLine> PeriodResourceLines(Guid orchardId, DateOnly fromDate, DateOnly toDate)
    {
        var periodTasks = PeriodTaskLines(orchardId, fromDate, toDate)
            .Where(t => t.Status == CareTaskStatus.Verified);

        return context.TaskResources.AsNoTracking()
            .Where(r => r.ActualQuantityUsed > 0)
            .Join(
                periodTasks,
                r => r.CareTaskId,
                t => t.TaskId,
                (r, t) => new ResourceLine
                {
                    TaskId = t.TaskId,
                    ZoneId = t.ZoneId,
                    SeasonId = t.SeasonId,
                    KnownCost = r.CostBasisAtPosting != null ? r.ActualQuantityUsed!.Value * r.CostBasisAtPosting.Value : 0m,
                    UnknownCount = r.CostBasisAtPosting == null ? 1 : 0
                });
    }

    private IQueryable<ExpenseLine> PeriodExpenseLines(Guid orchardId, DateOnly fromDate, DateOnly toDate)
    {
        var allTasks = AllTaskLines(orchardId);

        return from e in context.OperationalExpenses.AsNoTracking()
               where e.MemberOrchardId == orchardId && e.ExpenseDate >= fromDate && e.ExpenseDate <= toDate
               join t in allTasks on e.RelatedCareTaskId equals (Guid?)t.TaskId into g
               from tl in g.DefaultIfEmpty()
               select new ExpenseLine
               {
                   Amount = e.Amount,
                   Category = e.Category,
                   LinkedTaskId = e.RelatedCareTaskId,
                   LinkedZoneId = e.RelatedZoneId,
                   LinkedSeasonId = e.RelatedCropSeasonId,
                   TaskZoneId = tl != null ? tl.ZoneId : null,
                   TaskSeasonId = tl != null ? tl.SeasonId : null,
                   SeasonZoneId = e.RelatedCropSeason != null ? (Guid?)e.RelatedCropSeason.ZoneId : null
               };
    }
}
