using System.Data;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CareSchedule;
using HQSCare.Application.Features.CareSchedule.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using HQSCare.Application.Features.CareSchedule.Common;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class CareScheduleQueries(ApplicationDbContext context, ICurrentUser? actor = null) : ICareScheduleQueries
{
    public async Task<CareScheduleResponse?> GetScheduleTimelineAsync(
        Guid orchardId,
        Guid ownerId,
        Guid? cropSeasonId,
        Guid? zoneId,
        Guid? stageId,
        DateOnly? fromDate,
        DateOnly? toDate,
        string? careType,
        string? status,
        string? operationalState,
        int pageNumber,
        int pageSize,
        DateOnly asOfDate,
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

        // Fail closed when ALLOW_SNAPSHOT_ISOLATION is disabled before acquiring a Snapshot transaction.
        var snapshotState = await context.Database
            .SqlQueryRaw<int>(
                "SELECT CAST([snapshot_isolation_state] AS int) AS [Value] FROM [sys].[databases] WHERE [database_id] = DB_ID()")
            .FirstOrDefaultAsync(ct);

        if (snapshotState != 1)
        {
            throw new SnapshotIsolationUnavailableException();
        }

        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Snapshot, ct);

            // Execute the first Snapshot read against user tables so SQL Server anchors the snapshot XSN immediately.
            var technical = cropSeasonId.HasValue && SeasonAuthority.CanManage(actor);
            var orchard = await context.MemberOrchards
                .AsNoTracking()
                .Where(o => o.Id == orchardId && (technical ? o.OwnerId != null : o.OwnerId == ownerId))
                .Select(o => new { o.Id, o.OrchardName })
                .FirstOrDefaultAsync(ct);

            if (orchard is null)
            {
                return null;
            }

            string? cropSeasonName = null;
            bool? hasSeasonalPlan = null;
            if (cropSeasonId.HasValue)
            {
                var seasonHeader = await context.CropSeasons
                    .AsNoTracking()
                    .Where(s => s.Id == cropSeasonId.Value && s.Zone != null && s.Zone.MemberOrchardId == orchardId)
                    .Select(s => new
                    {
                        s.SeasonName,
                        HasPlan = s.CarePlan != null
                    })
                    .FirstOrDefaultAsync(ct);

                if (seasonHeader is null)
                {
                    return null;
                }

                cropSeasonName = seasonHeader.SeasonName;
                hasSeasonalPlan = seasonHeader.HasPlan;
            }

            var filters = ParsedScheduleFilters.Parse(careType, status, operationalState);

            var actualQuery = BuildFilteredActualQuery(orchardId, cropSeasonId, zoneId, stageId, fromDate, toDate, filters, asOfDate);
            var expectedQuery = BuildFilteredExpectedQuery(orchardId, cropSeasonId, zoneId, stageId, fromDate, toDate, filters, asOfDate);

            var actualSummary = filters.IncludeActualBranch
                ? await actualQuery
                    .GroupBy(_ => 1)
                    .Select(g => new ActualSummaryCounts
                    {
                        Total = g.Count(),
                        Overdue = g.Sum(t =>
                            t.ExecutionDate < asOfDate &&
                            (t.Status == CareTaskStatus.Scheduled || t.Status == CareTaskStatus.InProgress)
                                ? 1
                                : 0),
                        Due = g.Sum(t =>
                            t.ExecutionDate == asOfDate &&
                            (t.Status == CareTaskStatus.Scheduled || t.Status == CareTaskStatus.InProgress)
                                ? 1
                                : 0),
                        WaitingVerification = g.Sum(t => t.Status == CareTaskStatus.Completed ? 1 : 0),
                        CompletedVerified = g.Sum(t =>
                            t.Status == CareTaskStatus.Completed || t.Status == CareTaskStatus.Verified
                                ? 1
                                : 0)
                    })
                    .FirstOrDefaultAsync(ct)
                : null;

            var expectedSummary = filters.IncludeExpectedBranch
                ? await expectedQuery
                    .GroupBy(_ => 1)
                    .Select(g => new ExpectedSummaryCounts
                    {
                        Total = g.Count(),
                        Overdue = g.Sum(e => e.ExpectedDate < asOfDate ? 1 : 0),
                        Due = g.Sum(e => e.ExpectedDate == asOfDate ? 1 : 0)
                    })
                    .FirstOrDefaultAsync(ct)
                : null;

            var totalItems = (actualSummary?.Total ?? 0) + (expectedSummary?.Total ?? 0);
            var summaryMetrics = new CareScheduleSummaryResponse
            {
                TotalItems = totalItems,
                OverdueCount = (actualSummary?.Overdue ?? 0) + (expectedSummary?.Overdue ?? 0),
                DueCount = (actualSummary?.Due ?? 0) + (expectedSummary?.Due ?? 0),
                WaitingVerificationCount = actualSummary?.WaitingVerification ?? 0,
                CompletedVerifiedCount = actualSummary?.CompletedVerified ?? 0,
                PlannedCount = expectedSummary?.Total ?? 0
            };

            List<CareScheduleItemResponse> items = [];
            if (totalItems > 0 && offset < totalItems)
            {
                items = await LoadPagedItemsAsync(
                    actualQuery,
                    expectedQuery,
                    filters,
                    (int)offset,
                    pageSize,
                    asOfDate,
                    ct);
            }

            await transaction.CommitAsync(ct);

            var totalPages = totalItems > 0 ? (int)Math.Ceiling(totalItems / (double)pageSize) : 0;
            return new CareScheduleResponse
            {
                OrchardId = orchard.Id,
                OrchardName = orchard.OrchardName,
                CropSeasonId = cropSeasonId,
                CropSeasonName = cropSeasonName,
                HasSeasonalPlan = hasSeasonalPlan,
                AsOfDate = asOfDate,
                SummaryMetrics = summaryMetrics,
                PagedTimeline = new PagedTimelineResponse
                {
                    Items = items,
                    Metadata = new PaginationMetadata(
                        PageNumber: pageNumber,
                        PageSize: pageSize,
                        TotalCount: totalItems,
                        TotalPages: totalPages,
                        HasPreviousPage: pageNumber > 1,
                        HasNextPage: pageNumber < totalPages)
                }
            };
        }
        catch (Exception ex) when (IsSnapshotUnavailableSqlException(ex))
        {
            throw new SnapshotIsolationUnavailableException("Consistent read snapshot isolation is unavailable.", ex);
        }
    }

    private IQueryable<CareTask> BuildFilteredActualQuery(
        Guid orchardId,
        Guid? cropSeasonId,
        Guid? zoneId,
        Guid? stageId,
        DateOnly? fromDate,
        DateOnly? toDate,
        ParsedScheduleFilters filters,
        DateOnly asOfDate)
    {
        var query = context.CareTasks
            .AsNoTracking()
            .Where(t => t.MemberOrchardId == orchardId
                && t.Status != CareTaskStatus.PendingScheduling
                && t.ExecutionDate != null);

        if (cropSeasonId.HasValue)
        {
            var seasonId = cropSeasonId.Value;
            query = query.Where(t => t.CropSeasonId == seasonId);
        }
        else
        {
            query = query.Where(t =>
                t.CropSeasonId == null ||
                (t.CropSeason != null &&
                 (t.CropSeason.Status == CropSeasonStatus.Active ||
                  t.CropSeason.Status == CropSeasonStatus.Closed)));
        }

        if (stageId.HasValue)
        {
            var stId = stageId.Value;
            query = query.Where(t => t.CropSeasonStageId == stId);
        }

        if (zoneId.HasValue)
        {
            var zId = zoneId.Value;
            query = query.Where(t =>
                t.TargetZoneId == zId ||
                (t.TargetRow != null && t.TargetRow.ZoneId == zId) ||
                (t.TargetPlant != null &&
                 t.TargetPlant.PlantPosition != null &&
                 t.TargetPlant.PlantPosition.PlantingRow != null &&
                 t.TargetPlant.PlantPosition.PlantingRow.ZoneId == zId) ||
                t.TargetPlants.Any(tp =>
                    tp.Plant != null &&
                    tp.Plant.PlantPosition != null &&
                    tp.Plant.PlantPosition.PlantingRow != null &&
                    tp.Plant.PlantPosition.PlantingRow.ZoneId == zId));
        }

        if (fromDate.HasValue)
        {
            var from = fromDate.Value;
            query = query.Where(t => t.ExecutionDate >= from);
        }

        if (toDate.HasValue)
        {
            var to = toDate.Value;
            query = query.Where(t => t.ExecutionDate <= to);
        }

        if (filters.CareTypeRecurrence.HasValue)
        {
            var recurrence = filters.CareTypeRecurrence.Value;
            query = query.Where(t =>
                t.ExpectedCare != null &&
                t.ExpectedCare.CareAction != null &&
                t.ExpectedCare.CareAction.Recurrence == recurrence);
        }

        if (filters.HasStatusFilter)
        {
            var allowScheduled = filters.AllowScheduled;
            var allowInProgress = filters.AllowInProgress;
            var allowCompleted = filters.AllowCompleted;
            var allowVerified = filters.AllowVerified;
            var allowCancelled = filters.AllowCancelled;

            query = query.Where(t =>
                (allowScheduled && t.Status == CareTaskStatus.Scheduled) ||
                (allowInProgress && t.Status == CareTaskStatus.InProgress) ||
                (allowCompleted && t.Status == CareTaskStatus.Completed) ||
                (allowVerified && t.Status == CareTaskStatus.Verified) ||
                (allowCancelled && t.Status == CareTaskStatus.Cancelled));
        }

        if (filters.HasOperationalStateFilter)
        {
            var allowWaiting = filters.AllowWaitingVerification;
            var allowOverdue = filters.AllowOverdue;
            var allowDue = filters.AllowDue;
            var allowNormal = filters.AllowNormal;

            query = query.Where(t =>
                (allowWaiting && t.Status == CareTaskStatus.Completed) ||
                (allowOverdue &&
                 t.ExecutionDate < asOfDate &&
                 (t.Status == CareTaskStatus.Scheduled || t.Status == CareTaskStatus.InProgress)) ||
                (allowDue &&
                 t.ExecutionDate == asOfDate &&
                 (t.Status == CareTaskStatus.Scheduled || t.Status == CareTaskStatus.InProgress)) ||
                (allowNormal &&
                 (t.Status == CareTaskStatus.Verified ||
                  t.Status == CareTaskStatus.Cancelled ||
                  ((t.Status == CareTaskStatus.Scheduled || t.Status == CareTaskStatus.InProgress) &&
                   t.ExecutionDate > asOfDate))));
        }

        return query;
    }

    private IQueryable<ExpectedCare> BuildFilteredExpectedQuery(
        Guid orchardId,
        Guid? cropSeasonId,
        Guid? zoneId,
        Guid? stageId,
        DateOnly? fromDate,
        DateOnly? toDate,
        ParsedScheduleFilters filters,
        DateOnly asOfDate)
    {
        // Reconcile before filters and paging. Generated work and its manual replacements represent only their own occurrence.
        var query = context.ExpectedCares
            .AsNoTracking()
            .Where(e =>
                e.CropSeasonStage != null &&
                e.CropSeasonStage.Status == CropSeasonStageStatus.Active &&
                e.CropSeasonStage.CropSeason != null &&
                e.CropSeasonStage.CropSeason.Status == CropSeasonStatus.Active &&
                e.CropSeasonStage.CropSeason.CarePlan != null &&
                e.CropSeasonStage.CropSeason.Zone != null &&
                e.CropSeasonStage.CropSeason.Zone.MemberOrchardId == orchardId &&
                !context.CareTasks.Any(t =>
                    t.MemberOrchardId == orchardId &&
                    t.ExpectedCareId == e.Id &&
                    (t.ExpectedCareOccurrenceNumber == e.OccurrenceNumber ||
                     (!t.IsPlanGenerated && !context.CareTasks.Any(generated =>
                         generated.IsPlanGenerated &&
                         generated.ExpectedCareId == e.Id &&
                         generated.ExpectedCareOccurrenceNumber == t.ExpectedCareOccurrenceNumber))) &&
                    (t.Status == CareTaskStatus.Scheduled ||
                     t.Status == CareTaskStatus.InProgress ||
                     t.Status == CareTaskStatus.Completed ||
                     (t.Status == CareTaskStatus.Verified && (t.IsPlanGenerated || t.ExecutionDate >= e.ExpectedDate)))));

        if (cropSeasonId.HasValue)
        {
            var seasonId = cropSeasonId.Value;
            query = query.Where(e => e.CropSeasonStage!.CropSeasonId == seasonId);
        }

        if (stageId.HasValue)
        {
            var stId = stageId.Value;
            query = query.Where(e => e.CropSeasonStageId == stId);
        }

        if (zoneId.HasValue)
        {
            var zId = zoneId.Value;
            query = query.Where(e => e.CropSeasonStage!.CropSeason!.ZoneId == zId);
        }

        if (fromDate.HasValue)
        {
            var from = fromDate.Value;
            query = query.Where(e => e.ExpectedDate >= from);
        }

        if (toDate.HasValue)
        {
            var to = toDate.Value;
            query = query.Where(e => e.ExpectedDate <= to);
        }

        if (filters.CareTypeRecurrence.HasValue)
        {
            var recurrence = filters.CareTypeRecurrence.Value;
            query = query.Where(e =>
                e.CareAction != null &&
                e.CareAction.Recurrence == recurrence);
        }

        if (filters.HasOperationalStateFilter)
        {
            var allowOverdue = filters.AllowOverdue;
            var allowDue = filters.AllowDue;
            var allowNormal = filters.AllowNormal;

            query = query.Where(e =>
                (allowOverdue && e.ExpectedDate < asOfDate) ||
                (allowDue && e.ExpectedDate == asOfDate) ||
                (allowNormal && e.ExpectedDate > asOfDate));
        }

        return query;
    }

    private async Task<List<CareScheduleItemResponse>> LoadPagedItemsAsync(
        IQueryable<CareTask> actualQuery,
        IQueryable<ExpectedCare> expectedQuery,
        ParsedScheduleFilters filters,
        int offset,
        int pageSize,
        DateOnly asOfDate,
        CancellationToken ct)
    {
        IQueryable<ScheduleKeyRow> keyQuery;
        if (filters.IncludeActualBranch && filters.IncludeExpectedBranch)
        {
            var actualKeys = actualQuery.Select(t => new ScheduleKeyRow
            {
                Id = t.Id,
                ItemKindOrder = 1,
                ScheduledDate = t.ExecutionDate!.Value
            });

            var expectedKeys = expectedQuery.Select(e => new ScheduleKeyRow
            {
                Id = e.Id,
                ItemKindOrder = 2,
                ScheduledDate = e.ExpectedDate
            });

            keyQuery = actualKeys.Concat(expectedKeys);
        }
        else if (filters.IncludeActualBranch)
        {
            keyQuery = actualQuery.Select(t => new ScheduleKeyRow
            {
                Id = t.Id,
                ItemKindOrder = 1,
                ScheduledDate = t.ExecutionDate!.Value
            });
        }
        else if (filters.IncludeExpectedBranch)
        {
            keyQuery = expectedQuery.Select(e => new ScheduleKeyRow
            {
                Id = e.Id,
                ItemKindOrder = 2,
                ScheduledDate = e.ExpectedDate
            });
        }
        else
        {
            return [];
        }

        var pageKeys = await keyQuery
            .OrderBy(k => k.ScheduledDate)
            .ThenBy(k => k.ItemKindOrder)
            .ThenBy(k => k.Id)
            .Skip(offset)
            .Take(pageSize)
            .ToListAsync(ct);

        if (pageKeys.Count == 0)
        {
            return [];
        }

        var actualPageIds = pageKeys
            .Where(k => k.ItemKindOrder == 1)
            .Select(k => k.Id)
            .ToList();
        var expectedPageIds = pageKeys
            .Where(k => k.ItemKindOrder == 2)
            .Select(k => k.Id)
            .ToList();

        Dictionary<Guid, CareScheduleItemResponse> actualById = actualPageIds.Count > 0
            ? await LoadActualDtosByIdAsync(actualPageIds, asOfDate, ct)
            : new();

        Dictionary<Guid, CareScheduleItemResponse> expectedById = expectedPageIds.Count > 0
            ? await LoadExpectedDtosByIdAsync(expectedPageIds, asOfDate, ct)
            : new();

        var result = new List<CareScheduleItemResponse>(pageKeys.Count);
        foreach (var key in pageKeys)
        {
            if (key.ItemKindOrder == 1 && actualById.TryGetValue(key.Id, out var actualDto))
            {
                result.Add(actualDto);
            }
            else if (key.ItemKindOrder == 2 && expectedById.TryGetValue(key.Id, out var expectedDto))
            {
                result.Add(expectedDto);
            }
        }

        return result;
    }

    private async Task<Dictionary<Guid, CareScheduleItemResponse>> LoadActualDtosByIdAsync(
        List<Guid> actualPageIds,
        DateOnly asOfDate,
        CancellationToken ct)
    {
        var projected = await context.CareTasks
            .AsNoTracking()
            .Where(t => actualPageIds.Contains(t.Id))
            .Select(t => new ActualProjectedRow
            {
                Id = t.Id,
                ScheduledDate = t.ExecutionDate!.Value,
                Status = t.Status,
                TaskType = t.TaskType,
                CareActionId = t.ExpectedCare != null ? t.ExpectedCare.CareActionId : null,
                CareActionName = t.ExpectedCare != null && t.ExpectedCare.CareAction != null
                    ? t.ExpectedCare.CareAction.CareType
                    : null,
                CropSeasonId = t.CropSeasonId,
                CropSeasonName = t.CropSeason != null ? t.CropSeason.SeasonName : null,
                CropSeasonStageId = t.CropSeasonStageId,
                CropSeasonStageName = t.CropSeasonStage != null ? t.CropSeasonStage.StageName : null,
                TargetScope = t.TargetScope!.Value,
                TargetDescription = t.TargetScope == CareTaskTargetScope.Zone
                    ? (t.TargetZone != null ? t.TargetZone.ZoneName : "Zone")
                    : t.TargetScope == CareTaskTargetScope.Row
                        ? (t.TargetRow != null ? t.TargetRow.RowName : "Row")
                        : t.TargetScope == CareTaskTargetScope.Plant
                            ? (t.TargetPlant != null ? "Plant " + t.TargetPlantId : "Plant")
                            : "Specific Plants",
                ExecutionMethod = t.ExecutionMethod!.Value,
                ExpectedCareId = t.ExpectedCareId,
                RowVersion = t.RowVersion,
                EnforcementLevel = t.ExpectedCare != null ? t.ExpectedCare.EnforcementLevel.ToString() : null,
                DueWindowStart = t.ExpectedCare != null ? t.ExpectedCare.DueWindowStart : null,
                DueWindowEnd = t.ExpectedCare != null ? t.ExpectedCare.DueWindowEnd : null,
                ComplianceStatus = t.ExpectedCare != null ? t.ExpectedCare.ComplianceStatus.ToString() : null
            })
            .ToListAsync(ct);

        var dict = new Dictionary<Guid, CareScheduleItemResponse>(projected.Count);
        foreach (var row in projected)
        {
            var statusStr = row.Status.ToString();
            var operationalState = CareScheduleOperationalState.ComputeState("ActualTask", statusStr, row.ScheduledDate, asOfDate);

            dict[row.Id] = new CareScheduleItemResponse
            {
                Id = row.Id,
                ItemKind = "ActualTask",
                ScheduledDate = row.ScheduledDate,
                Status = statusStr,
                OperationalState = operationalState,
                IsOverdue = CareScheduleOperationalState.ComputeIsOverdue(statusStr, row.ScheduledDate, asOfDate),
                IsDue = CareScheduleOperationalState.ComputeIsDue(statusStr, row.ScheduledDate, asOfDate),
                IsWaitingVerification = CareScheduleOperationalState.ComputeIsWaitingVerification("ActualTask", statusStr),
                TaskType = row.TaskType.ToString(),
                CareActionId = row.CareActionId,
                CareActionName = row.CareActionName,
                CropSeasonId = row.CropSeasonId,
                CropSeasonName = row.CropSeasonName,
                CropSeasonStageId = row.CropSeasonStageId,
                CropSeasonStageName = row.CropSeasonStageName,
                TargetScope = row.TargetScope.ToString(),
                TargetDescription = row.TargetDescription,
                ExecutionMethod = row.ExecutionMethod.ToString(),
                ExpectedCareId = row.ExpectedCareId,
                RowVersion = Convert.ToBase64String(row.RowVersion),
                EnforcementLevel = row.EnforcementLevel,
                DueWindowStart = row.DueWindowStart,
                DueWindowEnd = row.DueWindowEnd,
                ComplianceStatus = row.ComplianceStatus
            };
        }

        return dict;
    }

    private async Task<Dictionary<Guid, CareScheduleItemResponse>> LoadExpectedDtosByIdAsync(
        List<Guid> expectedPageIds,
        DateOnly asOfDate,
        CancellationToken ct)
    {
        var reschedules = context.CarePlanAdjustments.AsNoTracking().CurrentApprovedReschedules();
        var pendingTasks = context.CareTasks.PlanGeneratedPendingTasks();
        var projected = await context.ExpectedCares
            .AsNoTracking()
            .Where(e => expectedPageIds.Contains(e.Id))
            .Select(e => new ExpectedProjectedRow
            {
                Id = e.Id,
                ScheduledDate = e.ExpectedDate,
                PendingCareTaskId = e.EnforcementLevel == CareEnforcementLevel.Mandatory
                    && e.ComplianceStatus != ExpectedCareComplianceStatus.Verified
                    && e.VerifiedCareTaskId == null
                    && (e.ComplianceStatus != ExpectedCareComplianceStatus.ExceptionApproved
                        || reschedules.Any(a => a.SeasonalCarePlan!.CropSeasonId == e.CropSeasonStage!.CropSeasonId
                            && a.TargetCropSeasonStageId == e.CropSeasonStageId
                            && a.CareActionId == e.CareActionId
                            && a.AppliedExpectedDate == e.ExpectedDate))
                    && e.CropSeasonStage != null
                    && e.CropSeasonStage.Status == CropSeasonStageStatus.Active
                    && e.CropSeasonStage.CropSeason != null
                    && e.CropSeasonStage.CropSeason.Status == CropSeasonStatus.Active
                    && e.CropSeasonStage.CropSeason.Zone != null
                        ? pendingTasks
                            .Where(t => t.ExpectedCareId == e.Id
                                && t.ExpectedCareOccurrenceNumber == e.OccurrenceNumber
                                && t.CropSeasonStageId == e.CropSeasonStageId
                                && t.CropSeasonId == e.CropSeasonStage.CropSeasonId
                                && t.MemberOrchardId == e.CropSeasonStage.CropSeason.Zone.MemberOrchardId)
                            .Select(t => (Guid?)t.Id)
                            .FirstOrDefault()
                        : null,
                CareActionId = e.CareActionId,
                CareActionName = e.CareAction != null ? e.CareAction.CareType : null,
                CropSeasonId = e.CropSeasonStage!.CropSeasonId,
                CropSeasonName = e.CropSeasonStage.CropSeason!.SeasonName,
                CropSeasonStageId = e.CropSeasonStageId,
                CropSeasonStageName = e.CropSeasonStage.StageName,
                TargetDescription = e.CropSeasonStage.CropSeason.Zone != null
                    ? e.CropSeasonStage.CropSeason.Zone.ZoneName
                    : "Zone",
                EnforcementLevel = e.EnforcementLevel.ToString(),
                DueWindowStart = e.DueWindowStart,
                DueWindowEnd = e.DueWindowEnd,
                ComplianceStatus = e.ComplianceStatus.ToString()
            })
            .ToListAsync(ct);

        var dict = new Dictionary<Guid, CareScheduleItemResponse>(projected.Count);
        foreach (var row in projected)
        {
            const string statusStr = "Planned";
            var operationalState = CareScheduleOperationalState.ComputeState("ExpectedCare", statusStr, row.ScheduledDate, asOfDate);

            dict[row.Id] = new CareScheduleItemResponse
            {
                Id = row.Id,
                ItemKind = "ExpectedCare",
                ScheduledDate = row.ScheduledDate,
                Status = statusStr,
                OperationalState = operationalState,
                IsOverdue = CareScheduleOperationalState.ComputeIsOverdue(statusStr, row.ScheduledDate, asOfDate),
                IsDue = CareScheduleOperationalState.ComputeIsDue(statusStr, row.ScheduledDate, asOfDate),
                IsWaitingVerification = false,
                TaskType = null,
                CareActionId = row.CareActionId,
                CareActionName = row.CareActionName,
                CropSeasonId = row.CropSeasonId,
                CropSeasonName = row.CropSeasonName,
                CropSeasonStageId = row.CropSeasonStageId,
                CropSeasonStageName = row.CropSeasonStageName,
                TargetScope = "Zone",
                TargetDescription = row.TargetDescription,
                ExecutionMethod = null,
                ExpectedCareId = row.Id,
                PendingCareTaskId = row.PendingCareTaskId,
                RowVersion = null,
                EnforcementLevel = row.EnforcementLevel,
                DueWindowStart = row.DueWindowStart,
                DueWindowEnd = row.DueWindowEnd,
                ComplianceStatus = row.ComplianceStatus
            };
        }

        return dict;
    }

    private static bool IsSnapshotUnavailableSqlException(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is SqlException sqlEx && sqlEx.Number is 3951 or 3952)
            {
                return true;
            }
        }

        return false;
    }

    private sealed class ScheduleKeyRow
    {
        public Guid Id { get; init; }
        public int ItemKindOrder { get; init; }
        public DateOnly ScheduledDate { get; init; }
    }

    private sealed class ActualSummaryCounts
    {
        public int Total { get; init; }
        public int Overdue { get; init; }
        public int Due { get; init; }
        public int WaitingVerification { get; init; }
        public int CompletedVerified { get; init; }
    }

    private sealed class ExpectedSummaryCounts
    {
        public int Total { get; init; }
        public int Overdue { get; init; }
        public int Due { get; init; }
    }

    private sealed class ActualProjectedRow
    {
        public Guid Id { get; init; }
        public DateOnly ScheduledDate { get; init; }
        public CareTaskStatus Status { get; init; }
        public CareTaskType TaskType { get; init; }
        public Guid? CareActionId { get; init; }
        public string? CareActionName { get; init; }
        public Guid? CropSeasonId { get; init; }
        public string? CropSeasonName { get; init; }
        public Guid? CropSeasonStageId { get; init; }
        public string? CropSeasonStageName { get; init; }
        public CareTaskTargetScope TargetScope { get; init; }
        public string TargetDescription { get; init; } = string.Empty;
        public CareTaskExecutionMethod ExecutionMethod { get; init; }
        public Guid? ExpectedCareId { get; init; }
        public byte[] RowVersion { get; init; } = [];
        public string? EnforcementLevel { get; init; }
        public DateOnly? DueWindowStart { get; init; }
        public DateOnly? DueWindowEnd { get; init; }
        public string? ComplianceStatus { get; init; }
    }

    private sealed class ExpectedProjectedRow
    {
        public Guid Id { get; init; }
        public DateOnly ScheduledDate { get; init; }
        public Guid? PendingCareTaskId { get; init; }
        public Guid CareActionId { get; init; }
        public string? CareActionName { get; init; }
        public Guid CropSeasonId { get; init; }
        public string CropSeasonName { get; init; } = string.Empty;
        public Guid CropSeasonStageId { get; init; }
        public string CropSeasonStageName { get; init; } = string.Empty;
        public string TargetDescription { get; init; } = string.Empty;
        public string EnforcementLevel { get; init; } = string.Empty;
        public DateOnly DueWindowStart { get; init; }
        public DateOnly DueWindowEnd { get; init; }
        public string ComplianceStatus { get; init; } = string.Empty;
    }

    private sealed class ParsedScheduleFilters
    {
        public CareActionRecurrence? CareTypeRecurrence { get; init; }
        public bool HasStatusFilter { get; init; }
        public bool AllowScheduled { get; init; }
        public bool AllowInProgress { get; init; }
        public bool AllowCompleted { get; init; }
        public bool AllowVerified { get; init; }
        public bool AllowCancelled { get; init; }
        public bool AllowPlanned { get; init; }
        public bool HasOperationalStateFilter { get; init; }
        public bool AllowWaitingVerification { get; init; }
        public bool AllowOverdue { get; init; }
        public bool AllowDue { get; init; }
        public bool AllowNormal { get; init; }

        public bool IncludeActualBranch =>
            (!HasStatusFilter || AllowScheduled || AllowInProgress || AllowCompleted || AllowVerified || AllowCancelled) &&
            (!HasOperationalStateFilter || AllowWaitingVerification || AllowOverdue || AllowDue || AllowNormal);

        public bool IncludeExpectedBranch =>
            (!HasStatusFilter || AllowPlanned) &&
            (!HasOperationalStateFilter || AllowOverdue || AllowDue || AllowNormal);

        public static ParsedScheduleFilters Parse(string? careType, string? status, string? operationalState)
        {
            CareActionRecurrence? recurrence = null;
            if (!string.IsNullOrWhiteSpace(careType))
            {
                var trimmed = careType.Trim();
                if (string.Equals(trimmed, nameof(CareActionRecurrence.Recurring), StringComparison.OrdinalIgnoreCase))
                {
                    recurrence = CareActionRecurrence.Recurring;
                }
                else if (string.Equals(trimmed, nameof(CareActionRecurrence.OneTime), StringComparison.OrdinalIgnoreCase))
                {
                    recurrence = CareActionRecurrence.OneTime;
                }
            }

            var hasStatus = false;
            bool allowScheduled = false, allowInProgress = false, allowCompleted = false, allowVerified = false, allowCancelled = false, allowPlanned = false;
            if (status is not null)
            {
                hasStatus = true;
                foreach (var token in status.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    if (string.Equals(token, nameof(CareTaskStatus.Scheduled), StringComparison.OrdinalIgnoreCase))
                    {
                        allowScheduled = true;
                    }
                    else if (string.Equals(token, nameof(CareTaskStatus.InProgress), StringComparison.OrdinalIgnoreCase))
                    {
                        allowInProgress = true;
                    }
                    else if (string.Equals(token, nameof(CareTaskStatus.Completed), StringComparison.OrdinalIgnoreCase))
                    {
                        allowCompleted = true;
                    }
                    else if (string.Equals(token, nameof(CareTaskStatus.Verified), StringComparison.OrdinalIgnoreCase))
                    {
                        allowVerified = true;
                    }
                    else if (string.Equals(token, nameof(CareTaskStatus.Cancelled), StringComparison.OrdinalIgnoreCase))
                    {
                        allowCancelled = true;
                    }
                    else if (string.Equals(token, "Planned", StringComparison.OrdinalIgnoreCase))
                    {
                        allowPlanned = true;
                    }
                }
            }

            var hasOpState = false;
            bool allowWaiting = false, allowOverdue = false, allowDue = false, allowNormal = false;
            if (operationalState is not null)
            {
                hasOpState = true;
                foreach (var token in operationalState.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    if (string.Equals(token, CareScheduleOperationalState.WaitingVerification, StringComparison.OrdinalIgnoreCase))
                    {
                        allowWaiting = true;
                    }
                    else if (string.Equals(token, CareScheduleOperationalState.Overdue, StringComparison.OrdinalIgnoreCase))
                    {
                        allowOverdue = true;
                    }
                    else if (string.Equals(token, CareScheduleOperationalState.Due, StringComparison.OrdinalIgnoreCase))
                    {
                        allowDue = true;
                    }
                    else if (string.Equals(token, CareScheduleOperationalState.Normal, StringComparison.OrdinalIgnoreCase))
                    {
                        allowNormal = true;
                    }
                }
            }

            return new ParsedScheduleFilters
            {
                CareTypeRecurrence = recurrence,
                HasStatusFilter = hasStatus,
                AllowScheduled = allowScheduled,
                AllowInProgress = allowInProgress,
                AllowCompleted = allowCompleted,
                AllowVerified = allowVerified,
                AllowCancelled = allowCancelled,
                AllowPlanned = allowPlanned,
                HasOperationalStateFilter = hasOpState,
                AllowWaitingVerification = allowWaiting,
                AllowOverdue = allowOverdue,
                AllowDue = allowDue,
                AllowNormal = allowNormal
            };
        }
    }
}
