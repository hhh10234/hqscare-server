using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Dashboards;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Dashboards.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class OrchardDashboardQueries(ApplicationDbContext context) : IOrchardDashboardQueries
{
    public async Task<IReadOnlyList<Guid>> GetOwnedOrchardIdsAsync(
        Guid ownerId, Guid? orchardId, CancellationToken ct = default)
    {
        var query = context.MemberOrchards.AsNoTracking().Where(o => o.OwnerId == ownerId);
        if (orchardId.HasValue)
        {
            query = query.Where(o => o.Id == orchardId.Value);
        }

        if (!orchardId.HasValue)
        {
            var legacyId = await LegacyOwnerOrchard.ResolveIdAsync(context, ownerId, ct);
            if (legacyId.HasValue)
            {
                query = query.Where(o => o.Id == legacyId.Value);
            }
        }

        return await query.OrderBy(o => o.Id).Select(o => o.Id).Take(2).ToListAsync(ct);
    }

    public async Task<OrchardOperationalDashboardResponse?> GetDashboardAsync(
        Guid orchardId,
        DateOnly asOfDate,
        int boundedLimit,
        CancellationToken ct = default)
    {
        var orchard = await context.MemberOrchards.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == orchardId, ct);

        if (orchard is null)
        {
            return null;
        }

        // 1. Identify active season IDs for this orchard to scope current-season metrics (SPEC §9.2 / R5 / F2)
        var activeSeasons = await context.CropSeasons.AsNoTracking()
            .Include(cs => cs.Zone)
            .Include(cs => cs.Stages)
                .ThenInclude(st => st.SeasonalStage)
            .Where(cs => cs.Zone!.MemberOrchardId == orchardId && cs.Status == CropSeasonStatus.Active)
            .OrderBy(cs => cs.Zone!.ZoneName)
            .ThenBy(cs => cs.StartDate)
            .ToListAsync(ct);

        var activeSeasonIds = activeSeasons.Select(cs => cs.Id).ToList();

        var harvestRecords = await context.HarvestRecords.AsNoTracking()
            .Where(hr => activeSeasonIds.Contains(hr.CropSeasonId))
            .ToListAsync(ct);

        var revenueTransactions = await context.RevenueTransactions.AsNoTracking()
            .Where(rt => activeSeasonIds.Contains(rt.CropSeasonId))
            .ToListAsync(ct);

        var verifiedResources = await context.TaskResources.AsNoTracking()
            .Where(tr => tr.CareTask!.CropSeasonId != null
                         && activeSeasonIds.Contains(tr.CareTask.CropSeasonId.Value)
                         && tr.CareTask.Status == CareTaskStatus.Verified
                         && tr.ActualQuantityUsed > 0)
            .Select(tr => new SeasonResourceCost(
                tr.CareTask!.CropSeasonId!.Value, tr.ActualQuantityUsed, tr.CostBasisAtPosting))
            .ToListAsync(ct);

        var laborTasks = await context.CareTasks.AsNoTracking()
            .Where(ctTask => ctTask.CropSeasonId != null
                             && activeSeasonIds.Contains(ctTask.CropSeasonId.Value)
                             && (ctTask.Status == CareTaskStatus.Completed || ctTask.Status == CareTaskStatus.Verified))
            .Select(ctTask => new SeasonLaborCost(ctTask.CropSeasonId!.Value, ctTask.TotalLaborCost))
            .ToListAsync(ct);

        var orchardExpenses = await context.OperationalExpenses.AsNoTracking()
            .Include(oe => oe.RelatedCareTask)
            .Where(oe => oe.MemberOrchardId == orchardId)
            .ToListAsync(ct);

        var currentSeasonSummaries = new List<CurrentSeasonZoneSummaryResponse>();
        bool anySeasonHasUnknownCost = false;
        bool anySeasonHasInconsistentAttribution = false;
        decimal totalDirectExpenses = 0m;

        foreach (var cs in activeSeasons)
        {
            var seasonYield = harvestRecords
                .Where(hr => hr.CropSeasonId == cs.Id)
                .Sum(hr => hr.TotalHarvestedQuantity);

            var seasonRevenue = revenueTransactions
                .Where(rt => rt.CropSeasonId == cs.Id)
                .Sum(rt => rt.Amount);

            var financials = CalculateSeasonFinancials(
                cs.Id, seasonRevenue, verifiedResources, laborTasks, orchardExpenses, totalDirectExpenses);
            totalDirectExpenses = financials.CumulativeDirectExpenses;
            anySeasonHasUnknownCost |= financials.HasUnknownCost;
            anySeasonHasInconsistentAttribution |= financials.HasInconsistentAttribution;

            var activeStage = cs.Stages?.FirstOrDefault(st => st.Status == CropSeasonStageStatus.Active);
            var currentStageName = activeStage?.SeasonalStage != null
                ? activeStage.SeasonalStage.StageName
                : activeStage?.StageName;

            currentSeasonSummaries.Add(new CurrentSeasonZoneSummaryResponse(
                cs.Id,
                cs.SeasonName,
                cs.ZoneId,
                cs.Zone?.ZoneName ?? string.Empty,
                cs.StartDate,
                cs.EndDate,
                cs.Status.ToString(),
                currentStageName,
                seasonYield,
                seasonRevenue,
                financials.ConsumableCost,
                financials.HasUnknownCost,
                financials.RecordedLabor,
                financials.UnrecordedLaborCount,
                financials.HasUnrecordedLabor,
                financials.DirectExpenses,
                financials.EstimatedCost,
                financials.EstimatedMargin,
                financials.AttributionStatus));
        }

        decimal recordedRevenue = revenueTransactions.Sum(rt => rt.Amount);
        decimal totalVerifiedConsumableCost = verifiedResources
            .Where(r => r.CostBasisAtPosting != null)
            .Sum(r => (r.ActualQuantityUsed ?? 0m) * r.CostBasisAtPosting!.Value);
        bool hasUnknownCost = anySeasonHasUnknownCost;

        int unrecordedLaborCount = laborTasks.Count(t => t.TotalLaborCost == null);
        bool hasUnrecordedLabor = unrecordedLaborCount > 0;
        decimal totalRecordedLabor = laborTasks
            .Where(t => t.TotalLaborCost != null)
            .Sum(t => t.TotalLaborCost!.Value);

        string? costAttributionStatus;
        if (activeSeasons.Count > 0)
        {
            if (anySeasonHasInconsistentAttribution)
            {
                costAttributionStatus = "InconsistentAttribution";
            }
            else if (hasUnknownCost)
            {
                costAttributionStatus = "UnknownConsumableCost";
            }
            else
            {
                costAttributionStatus = "Attributed";
            }
        }
        else
        {
            costAttributionStatus = "NoActiveSeason";
        }

        decimal? estimatedOpCost = (hasUnknownCost || anySeasonHasInconsistentAttribution)
            ? null
            : (totalVerifiedConsumableCost + totalRecordedLabor + totalDirectExpenses);

        decimal? estimatedMargin = estimatedOpCost.HasValue
            ? (recordedRevenue - estimatedOpCost.Value)
            : null;

        // Tool purchase spending across all recorded time with unknown amount detection (R5 / SPEC §9.1)
        var toolPurchases = await context.InventoryMovements.AsNoTracking()
            .Where(im => im.InventoryItem!.MemberOrchardId == orchardId
                         && im.MovementType == MovementType.ToolPurchase)
            .Select(im => im.Amount)
            .ToListAsync(ct);

        bool hasUnknownToolSpending = toolPurchases.Any(amt => amt == null);
        decimal? toolSpending = hasUnknownToolSpending
            ? null
            : toolPurchases.Sum(amt => amt!.Value);

        var financialKpis = new OrchardFinancialKpiResponse(
            recordedRevenue,
            totalVerifiedConsumableCost,
            hasUnknownCost,
            totalRecordedLabor,
            unrecordedLaborCount,
            hasUnrecordedLabor,
            totalDirectExpenses,
            estimatedOpCost,
            estimatedMargin,
            toolSpending,
            hasUnknownToolSpending,
            costAttributionStatus);

        // 2. Active stages
        var activeStages = await context.CropSeasonStages.AsNoTracking()
            .Where(css => css.CropSeason!.Zone!.MemberOrchardId == orchardId
                         && css.CropSeason.Status == CropSeasonStatus.Active
                         && css.Status == CropSeasonStageStatus.Active)
            .OrderBy(css => css.StartDate)
            .ThenByDescending(css => css.Id)
            .Select(css => new ActiveStageSummaryResponse(
                css.CropSeasonId,
                css.CropSeason!.SeasonName,
                css.CropSeason.ZoneId,
                css.CropSeason.Zone!.ZoneName,
                css.Id,
                css.SeasonalStage != null ? css.SeasonalStage.StageName : css.StageName,
                css.StartDate ?? css.ExpectedReviewDate,
                css.ExpectedReviewDate))
            .ToListAsync(ct);

        // 3. Work sections for the orchard (Scheduled / InProgress) - includes tasks without season (R8)
        var workBaseQuery = context.CareTasks.AsNoTracking()
            .Include(ct => ct.CropSeason)
                .ThenInclude(cs => cs!.Zone)
            .Where(ct => ct.MemberOrchardId == orchardId
                         && (ct.Status == CareTaskStatus.Scheduled || ct.Status == CareTaskStatus.InProgress));

        // TodayWork
        var todayWorkQuery = workBaseQuery.Where(ct => ct.ExecutionDate == asOfDate);
        var todayWorkCount = await todayWorkQuery.CountAsync(ct);
        var todayWorkItems = await todayWorkQuery
            .OrderBy(ct => ct.ExecutionDate)
            .ThenByDescending(ct => ct.Id)
            .Take(boundedLimit)
            .Select(ct => new OrchardTaskSummaryResponse(
                ct.Id,
                ct.TaskType.ToString(),
                ct.ExecutionDate!.Value,
                ct.Status.ToString(),
                null,
                ct.TargetZoneId ?? (ct.CropSeason != null ? ct.CropSeason.ZoneId : (Guid?)null),
                ct.CropSeason != null && ct.CropSeason.Zone != null ? ct.CropSeason.Zone.ZoneName : null,
                ct.CropSeasonId))
            .ToListAsync(ct);

        // UpcomingWork (asOfDate < date <= asOfDate + 7)
        var upcomingEndDate = asOfDate.AddDays(7);
        var upcomingWorkQuery = workBaseQuery.Where(ct => ct.ExecutionDate > asOfDate && ct.ExecutionDate <= upcomingEndDate);
        var upcomingWorkCount = await upcomingWorkQuery.CountAsync(ct);
        var upcomingWorkItems = await upcomingWorkQuery
            .OrderBy(ct => ct.ExecutionDate)
            .ThenByDescending(ct => ct.Id)
            .Take(boundedLimit)
            .Select(ct => new OrchardTaskSummaryResponse(
                ct.Id,
                ct.TaskType.ToString(),
                ct.ExecutionDate!.Value,
                ct.Status.ToString(),
                null,
                ct.TargetZoneId ?? (ct.CropSeason != null ? ct.CropSeason.ZoneId : (Guid?)null),
                ct.CropSeason != null && ct.CropSeason.Zone != null ? ct.CropSeason.Zone.ZoneName : null,
                ct.CropSeasonId))
            .ToListAsync(ct);

        // OverdueWork (date < asOfDate)
        var overdueWorkQuery = workBaseQuery.Where(ct => ct.ExecutionDate < asOfDate);
        var overdueWorkCount = await overdueWorkQuery.CountAsync(ct);
        var overdueWorkItems = await overdueWorkQuery
            .OrderBy(ct => ct.ExecutionDate)
            .ThenByDescending(ct => ct.Id)
            .Take(boundedLimit)
            .Select(ct => new OrchardTaskSummaryResponse(
                ct.Id,
                ct.TaskType.ToString(),
                ct.ExecutionDate!.Value,
                ct.Status.ToString(),
                null,
                ct.TargetZoneId ?? (ct.CropSeason != null ? ct.CropSeason.ZoneId : (Guid?)null),
                ct.CropSeason != null && ct.CropSeason.Zone != null ? ct.CropSeason.Zone.ZoneName : null,
                ct.CropSeasonId))
            .ToListAsync(ct);

        // PendingVerification (Completed tasks) - includes tasks without season (R8)
        var pendingVerifQuery = context.CareTasks.AsNoTracking()
            .Include(ct => ct.CropSeason)
                .ThenInclude(cs => cs!.Zone)
            .Where(ct => ct.MemberOrchardId == orchardId
                         && ct.Status == CareTaskStatus.Completed);
        var pendingVerifCount = await pendingVerifQuery.CountAsync(ct);
        var pendingVerifItems = await pendingVerifQuery
            .OrderByDescending(ct => ct.ExecutionDate)
            .ThenByDescending(ct => ct.Id)
            .Take(boundedLimit)
            .Select(ct => new OrchardTaskSummaryResponse(
                ct.Id,
                ct.TaskType.ToString(),
                ct.ExecutionDate!.Value,
                ct.Status.ToString(),
                null,
                ct.TargetZoneId ?? (ct.CropSeason != null ? ct.CropSeason.ZoneId : (Guid?)null),
                ct.CropSeason != null && ct.CropSeason.Zone != null ? ct.CropSeason.Zone.ZoneName : null,
                ct.CropSeasonId))
            .ToListAsync(ct);

        // ExpectedCare (Due today & Overdue) in active stages
        var expectedCareBaseQuery = context.ExpectedCares.AsNoTracking()
            .Where(ec => ec.CropSeasonStage!.CropSeason!.Zone!.MemberOrchardId == orchardId
                         && ec.CropSeasonStage.CropSeason.Status == CropSeasonStatus.Active
                         && ec.CropSeasonStage.Status == CropSeasonStageStatus.Active
                         && ec.ComplianceStatus != ExpectedCareComplianceStatus.Verified
                         && ec.ComplianceStatus != ExpectedCareComplianceStatus.ExceptionApproved);

        var dueCareQuery = expectedCareBaseQuery.Where(ec => ec.DueWindowStart <= asOfDate && ec.DueWindowEnd >= asOfDate);
        var dueCareCount = await dueCareQuery.CountAsync(ct);
        var dueCareItems = await dueCareQuery
            .OrderBy(ec => ec.ExpectedDate)
            .ThenByDescending(ec => ec.Id)
            .Take(boundedLimit)
            .Select(ec => new OrchardExpectedCareSummaryResponse(
                ec.Id,
                ec.CareAction != null ? ec.CareAction.CareType : "Expected Care",
                ec.ExpectedDate,
                ec.CropSeasonStage!.SeasonalStage != null ? ec.CropSeasonStage.SeasonalStage.StageName : ec.CropSeasonStage.StageName,
                ec.CropSeasonStage.CropSeasonId,
                ec.CropSeasonStage.CropSeason!.SeasonName,
                ec.EnforcementLevel.ToString(),
                ec.DueWindowStart,
                ec.DueWindowEnd,
                ec.ComplianceStatus.ToString(),
                ec.OccurrenceNumber,
                context.CareTasks.Where(t => t.ExpectedCareId == ec.Id
                        && t.ExpectedCareOccurrenceNumber == ec.OccurrenceNumber
                        && t.CropSeasonId == ec.CropSeasonStage.CropSeasonId
                        && t.MemberOrchardId == orchardId && t.CropSeasonStageId == ec.CropSeasonStageId
                        && t.Status != CareTaskStatus.Cancelled)
                    .OrderByDescending(t => t.Status == CareTaskStatus.PendingScheduling).ThenBy(t => t.Id)
                    .Select(t => (Guid?)t.Id).FirstOrDefault(),
                context.CareTasks.Where(t => t.ExpectedCareId == ec.Id
                        && t.ExpectedCareOccurrenceNumber == ec.OccurrenceNumber
                        && t.CropSeasonId == ec.CropSeasonStage.CropSeasonId
                        && t.MemberOrchardId == orchardId && t.CropSeasonStageId == ec.CropSeasonStageId
                        && t.Status != CareTaskStatus.Cancelled)
                    .OrderByDescending(t => t.Status == CareTaskStatus.PendingScheduling).ThenBy(t => t.Id)
                    .Select(t => t.Status.ToString()).FirstOrDefault()))
            .ToListAsync(ct);

        var overdueCareQuery = expectedCareBaseQuery.Where(ec => ec.DueWindowEnd < asOfDate);
        var overdueCareCount = await overdueCareQuery.CountAsync(ct);
        var overdueCareItems = await overdueCareQuery
            .OrderBy(ec => ec.ExpectedDate)
            .ThenByDescending(ec => ec.Id)
            .Take(boundedLimit)
            .Select(ec => new OrchardExpectedCareSummaryResponse(
                ec.Id,
                ec.CareAction != null ? ec.CareAction.CareType : "Expected Care",
                ec.ExpectedDate,
                ec.CropSeasonStage!.SeasonalStage != null ? ec.CropSeasonStage.SeasonalStage.StageName : ec.CropSeasonStage.StageName,
                ec.CropSeasonStage.CropSeasonId,
                ec.CropSeasonStage.CropSeason!.SeasonName,
                ec.EnforcementLevel.ToString(),
                ec.DueWindowStart,
                ec.DueWindowEnd,
                ec.ComplianceStatus.ToString(),
                ec.OccurrenceNumber,
                context.CareTasks.Where(t => t.ExpectedCareId == ec.Id
                        && t.ExpectedCareOccurrenceNumber == ec.OccurrenceNumber
                        && t.CropSeasonId == ec.CropSeasonStage.CropSeasonId
                        && t.MemberOrchardId == orchardId && t.CropSeasonStageId == ec.CropSeasonStageId
                        && t.Status != CareTaskStatus.Cancelled)
                    .OrderByDescending(t => t.Status == CareTaskStatus.PendingScheduling).ThenBy(t => t.Id)
                    .Select(t => (Guid?)t.Id).FirstOrDefault(),
                context.CareTasks.Where(t => t.ExpectedCareId == ec.Id
                        && t.ExpectedCareOccurrenceNumber == ec.OccurrenceNumber
                        && t.CropSeasonId == ec.CropSeasonStage.CropSeasonId
                        && t.MemberOrchardId == orchardId && t.CropSeasonStageId == ec.CropSeasonStageId
                        && t.Status != CareTaskStatus.Cancelled)
                    .OrderByDescending(t => t.Status == CareTaskStatus.PendingScheduling).ThenBy(t => t.Id)
                    .Select(t => t.Status.ToString()).FirstOrDefault()))
            .ToListAsync(ct);

        // UnresolvedFindings
        var findingsQuery = context.Findings.AsNoTracking()
            .Where(f => f.MemberOrchardId == orchardId && f.Status != FindingStatus.Resolved && f.Status != FindingStatus.Cancelled);
        var findingsCount = await findingsQuery.CountAsync(ct);
        var findingItems = await findingsQuery
            .OrderByDescending(f => f.RecordedDate)
            .ThenByDescending(f => f.Id)
            .Take(boundedLimit)
            .Select(f => new OrchardFindingSummaryResponse(
                f.Id,
                f.Description,
                f.Status.ToString(),
                f.RecordedDate,
                f.AffectedScope.ToString(),
                f.AffectedZoneId))
            .ToListAsync(ct);

        // InventoryShortages
        var shortagesQuery = context.InventoryItems.AsNoTracking()
            .Where(ii => ii.MemberOrchardId == orchardId && ii.ItemType == InventoryItemType.ConsumableMaterial &&
                ii.OnHandQuantity - ii.ReservedQuantity < 0);
        var shortagesCount = await shortagesQuery.CountAsync(ct);
        var shortageItems = await shortagesQuery
            .OrderBy(ii => ii.OnHandQuantity - ii.ReservedQuantity)
            .ThenByDescending(ii => ii.Id)
            .Take(boundedLimit)
            .Select(ii => new OrchardInventoryShortageSummaryResponse(
                ii.Id,
                ii.ItemName,
                ii.ItemType.ToString(),
                ii.OnHandQuantity,
                ii.ReservedQuantity,
                ii.OnHandQuantity - ii.ReservedQuantity,
                ii.OnHandQuantity < 0,
                ii.StockUnit != null ? ii.StockUnit.Name : null))
            .ToListAsync(ct);

        return new OrchardOperationalDashboardResponse(
            orchard.Id,
            orchard.OrchardName,
            asOfDate,
            financialKpis,
            activeStages,
            new BoundedIndicatorSectionResponse<CurrentSeasonZoneSummaryResponse>(currentSeasonSummaries.Count, currentSeasonSummaries.Take(boundedLimit).ToList()),
            new BoundedIndicatorSectionResponse<OrchardTaskSummaryResponse>(todayWorkCount, todayWorkItems),
            new BoundedIndicatorSectionResponse<OrchardTaskSummaryResponse>(upcomingWorkCount, upcomingWorkItems),
            new BoundedIndicatorSectionResponse<OrchardTaskSummaryResponse>(overdueWorkCount, overdueWorkItems),
            new BoundedIndicatorSectionResponse<OrchardExpectedCareSummaryResponse>(dueCareCount, dueCareItems),
            new BoundedIndicatorSectionResponse<OrchardExpectedCareSummaryResponse>(overdueCareCount, overdueCareItems),
            new BoundedIndicatorSectionResponse<OrchardTaskSummaryResponse>(pendingVerifCount, pendingVerifItems),
            new BoundedIndicatorSectionResponse<OrchardFindingSummaryResponse>(findingsCount, findingItems),
            new BoundedIndicatorSectionResponse<OrchardInventoryShortageSummaryResponse>(shortagesCount, shortageItems));
    }

    public async Task<PaginatedList<OrchardIndicatorItemResponse>> GetIndicatorItemsAsync(
        Guid orchardId,
        string indicator,
        DateOnly asOfDate,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
    {
        return indicator switch
        {
            OrchardDashboardIndicators.TodayWork => await GetPagedTaskItemsAsync(
                orchardId, indicator,
                ct => (ct.Status == CareTaskStatus.Scheduled || ct.Status == CareTaskStatus.InProgress) && ct.ExecutionDate == asOfDate,
                pageNumber, pageSize, ct),

            OrchardDashboardIndicators.UpcomingWork => await GetPagedTaskItemsAsync(
                orchardId, indicator,
                ct => (ct.Status == CareTaskStatus.Scheduled || ct.Status == CareTaskStatus.InProgress) && ct.ExecutionDate > asOfDate && ct.ExecutionDate <= asOfDate.AddDays(7),
                pageNumber, pageSize, ct),

            OrchardDashboardIndicators.OverdueWork => await GetPagedTaskItemsAsync(
                orchardId, indicator,
                ct => (ct.Status == CareTaskStatus.Scheduled || ct.Status == CareTaskStatus.InProgress) && ct.ExecutionDate < asOfDate,
                pageNumber, pageSize, ct),

            OrchardDashboardIndicators.PendingVerification => await GetPagedTaskItemsAsync(
                orchardId, indicator,
                ct => ct.Status == CareTaskStatus.Completed,
                pageNumber, pageSize, ct),

            OrchardDashboardIndicators.DueCare => await GetPagedExpectedCareItemsAsync(
                orchardId, indicator,
                ec => ec.DueWindowStart <= asOfDate && ec.DueWindowEnd >= asOfDate,
                pageNumber, pageSize, ct),

            OrchardDashboardIndicators.OverdueCare => await GetPagedExpectedCareItemsAsync(
                orchardId, indicator,
                ec => ec.DueWindowEnd < asOfDate,
                pageNumber, pageSize, ct),

            OrchardDashboardIndicators.UnresolvedFindings => await GetPagedFindingsItemsAsync(
                orchardId, indicator, pageNumber, pageSize, ct),

            OrchardDashboardIndicators.InventoryShortages => await GetPagedShortageItemsAsync(
                orchardId, indicator, pageNumber, pageSize, ct),

            OrchardDashboardIndicators.ActiveSeasons => await GetPagedActiveSeasonsItemsAsync(
                orchardId, indicator, pageNumber, pageSize, ct),

            _ => new PaginatedList<OrchardIndicatorItemResponse>([], 0, pageNumber, pageSize)
        };
    }

    private async Task<PaginatedList<OrchardIndicatorItemResponse>> GetPagedTaskItemsAsync(
        Guid orchardId,
        string indicator,
        System.Linq.Expressions.Expression<Func<Domain.Entities.CareTask, bool>> predicate,
        int pageNumber,
        int pageSize,
        CancellationToken ct)
    {
        var query = context.CareTasks.AsNoTracking()
            .Where(ct => ct.MemberOrchardId == orchardId)
            .Where(predicate);

        var total = await query.CountAsync(ct);
        var skip = (int)Math.Min((long)(pageNumber - 1) * pageSize, int.MaxValue);

        var items = await query
            .OrderBy(ct => ct.ExecutionDate)
            .ThenByDescending(ct => ct.Id)
            .Skip(skip)
            .Take(pageSize)
            .Select(ct => new OrchardIndicatorItemResponse(
                indicator,
                ct.Id,
                ct.TaskType.ToString(),
                ct.Status.ToString(),
                ct.ExecutionDate,
                ct.CropSeason != null ? ct.CropSeason.SeasonName : string.Empty,
                ct.CropSeason != null && ct.CropSeason.Zone != null ? ct.CropSeason.Zone.ZoneName : string.Empty))
            .ToListAsync(ct);

        return new PaginatedList<OrchardIndicatorItemResponse>(items, total, pageNumber, pageSize);
    }

    private async Task<PaginatedList<OrchardIndicatorItemResponse>> GetPagedExpectedCareItemsAsync(
        Guid orchardId,
        string indicator,
        System.Linq.Expressions.Expression<Func<Domain.Entities.ExpectedCare, bool>> predicate,
        int pageNumber,
        int pageSize,
        CancellationToken ct)
    {
        var query = context.ExpectedCares.AsNoTracking()
            .Where(ec => ec.CropSeasonStage!.CropSeason!.Zone!.MemberOrchardId == orchardId
                         && ec.CropSeasonStage.CropSeason.Status == CropSeasonStatus.Active
                         && ec.CropSeasonStage.Status == CropSeasonStageStatus.Active
                         && ec.ComplianceStatus != ExpectedCareComplianceStatus.Verified
                         && ec.ComplianceStatus != ExpectedCareComplianceStatus.ExceptionApproved)
            .Where(predicate);

        var total = await query.CountAsync(ct);
        var skip = (int)Math.Min((long)(pageNumber - 1) * pageSize, int.MaxValue);

        var items = await query
            .OrderBy(ec => ec.ExpectedDate)
            .ThenByDescending(ec => ec.Id)
            .Skip(skip)
            .Take(pageSize)
            .Select(ec => new OrchardIndicatorItemResponse(
                indicator,
                ec.Id,
                ec.CareAction != null ? ec.CareAction.CareType : "Expected Care",
                ec.ComplianceStatus.ToString(),
                ec.ExpectedDate,
                ec.CropSeasonStage!.CropSeason!.SeasonName,
                ec.CropSeasonStage.SeasonalStage != null ? ec.CropSeasonStage.SeasonalStage.StageName : ec.CropSeasonStage.StageName,
                null,
                new OrchardExpectedCareSummaryResponse(ec.Id,
                    ec.CareAction != null ? ec.CareAction.CareType : "Expected Care", ec.ExpectedDate,
                    ec.CropSeasonStage.SeasonalStage != null ? ec.CropSeasonStage.SeasonalStage.StageName : ec.CropSeasonStage.StageName,
                    ec.CropSeasonStage.CropSeasonId,
                    ec.CropSeasonStage.CropSeason.SeasonName, ec.EnforcementLevel.ToString(),
                    ec.DueWindowStart, ec.DueWindowEnd, ec.ComplianceStatus.ToString(), ec.OccurrenceNumber,
                    context.CareTasks.Where(t => t.ExpectedCareId == ec.Id
                            && t.ExpectedCareOccurrenceNumber == ec.OccurrenceNumber
                            && t.CropSeasonId == ec.CropSeasonStage.CropSeasonId
                            && t.MemberOrchardId == orchardId && t.CropSeasonStageId == ec.CropSeasonStageId
                            && t.Status != CareTaskStatus.Cancelled)
                        .OrderByDescending(t => t.Status == CareTaskStatus.PendingScheduling).ThenBy(t => t.Id)
                        .Select(t => (Guid?)t.Id).FirstOrDefault(),
                    context.CareTasks.Where(t => t.ExpectedCareId == ec.Id
                            && t.ExpectedCareOccurrenceNumber == ec.OccurrenceNumber
                            && t.CropSeasonId == ec.CropSeasonStage.CropSeasonId
                            && t.MemberOrchardId == orchardId && t.CropSeasonStageId == ec.CropSeasonStageId
                            && t.Status != CareTaskStatus.Cancelled)
                        .OrderByDescending(t => t.Status == CareTaskStatus.PendingScheduling).ThenBy(t => t.Id)
                        .Select(t => t.Status.ToString()).FirstOrDefault())))
            .ToListAsync(ct);

        return new PaginatedList<OrchardIndicatorItemResponse>(items, total, pageNumber, pageSize);
    }

    private async Task<PaginatedList<OrchardIndicatorItemResponse>> GetPagedFindingsItemsAsync(
        Guid orchardId,
        string indicator,
        int pageNumber,
        int pageSize,
        CancellationToken ct)
    {
        var query = context.Findings.AsNoTracking()
            .Where(f => f.MemberOrchardId == orchardId && f.Status != FindingStatus.Resolved && f.Status != FindingStatus.Cancelled);

        var total = await query.CountAsync(ct);
        var skip = (int)Math.Min((long)(pageNumber - 1) * pageSize, int.MaxValue);

        var items = await query
            .OrderByDescending(f => f.RecordedDate)
            .ThenByDescending(f => f.Id)
            .Skip(skip)
            .Take(pageSize)
            .Select(f => new OrchardIndicatorItemResponse(
                indicator,
                f.Id,
                f.Description,
                f.Status.ToString(),
                f.RecordedDate,
                f.AffectedScope.ToString(),
                null))
            .ToListAsync(ct);

        return new PaginatedList<OrchardIndicatorItemResponse>(items, total, pageNumber, pageSize);
    }

    private async Task<PaginatedList<OrchardIndicatorItemResponse>> GetPagedShortageItemsAsync(
        Guid orchardId,
        string indicator,
        int pageNumber,
        int pageSize,
        CancellationToken ct)
    {
        var query = context.InventoryItems.AsNoTracking()
            .Where(ii => ii.MemberOrchardId == orchardId && ii.ItemType == InventoryItemType.ConsumableMaterial &&
                ii.OnHandQuantity - ii.ReservedQuantity < 0);

        var total = await query.CountAsync(ct);
        var skip = (int)Math.Min((long)(pageNumber - 1) * pageSize, int.MaxValue);

        var items = await query
            .OrderBy(ii => ii.OnHandQuantity - ii.ReservedQuantity)
            .ThenByDescending(ii => ii.Id)
            .Skip(skip)
            .Take(pageSize)
            .Select(ii => new OrchardIndicatorItemResponse(
                indicator,
                ii.Id,
                ii.ItemName,
                ii.ItemType.ToString(),
                null,
                $"OnHand: {ii.OnHandQuantity}, Reserved: {ii.ReservedQuantity}",
                $"Available: {ii.OnHandQuantity - ii.ReservedQuantity}"))
            .ToListAsync(ct);

        return new PaginatedList<OrchardIndicatorItemResponse>(items, total, pageNumber, pageSize);
    }

    private async Task<PaginatedList<OrchardIndicatorItemResponse>> GetPagedActiveSeasonsItemsAsync(
        Guid orchardId,
        string indicator,
        int pageNumber,
        int pageSize,
        CancellationToken ct)
    {
        var query = context.CropSeasons.AsNoTracking()
            .Where(cs => cs.Zone!.MemberOrchardId == orchardId && cs.Status == CropSeasonStatus.Active);

        var total = await query.CountAsync(ct);
        var skip = (int)Math.Min((long)(pageNumber - 1) * pageSize, int.MaxValue);

        var pagedSeasons = await query
            .Include(cs => cs.Zone)
            .Include(cs => cs.Variety)
            .Include(cs => cs.Stages!)
                .ThenInclude(st => st.SeasonalStage)
            .OrderBy(cs => cs.StartDate)
            .ThenByDescending(cs => cs.Id)
            .Skip(skip)
            .Take(pageSize)
            .ToListAsync(ct);

        var seasonIds = pagedSeasons.Select(cs => cs.Id).ToList();

        // Batch fetch yield for these seasons
        var yieldMap = await context.HarvestRecords.AsNoTracking()
            .Where(hr => seasonIds.Contains(hr.CropSeasonId))
            .GroupBy(hr => hr.CropSeasonId)
            .Select(g => new { CropSeasonId = g.Key, TotalYield = g.Sum(hr => hr.TotalHarvestedQuantity) })
            .ToDictionaryAsync(x => x.CropSeasonId, x => x.TotalYield, ct);

        // Batch fetch revenue for these seasons
        var revenueMap = await context.RevenueTransactions.AsNoTracking()
            .Where(rt => seasonIds.Contains(rt.CropSeasonId))
            .GroupBy(rt => rt.CropSeasonId)
            .Select(g => new { CropSeasonId = g.Key, TotalRevenue = g.Sum(rt => rt.Amount) })
            .ToDictionaryAsync(x => x.CropSeasonId, x => x.TotalRevenue, ct);

        // Batch fetch verified resources for these seasons
        var verifiedResources = await context.TaskResources.AsNoTracking()
            .Where(tr => tr.CareTask != null
                         && tr.CareTask.CropSeasonId != null
                         && seasonIds.Contains(tr.CareTask.CropSeasonId.Value)
                         && tr.CareTask.Status == CareTaskStatus.Verified
                         && tr.ActualQuantityUsed > 0)
            .Select(tr => new SeasonResourceCost(
                tr.CareTask!.CropSeasonId!.Value, tr.ActualQuantityUsed, tr.CostBasisAtPosting))
            .ToListAsync(ct);

        // Batch fetch labor tasks for these seasons
        var laborTasks = await context.CareTasks.AsNoTracking()
            .Where(ctTask => ctTask.CropSeasonId != null
                             && seasonIds.Contains(ctTask.CropSeasonId.Value)
                             && (ctTask.Status == CareTaskStatus.Completed || ctTask.Status == CareTaskStatus.Verified))
            .Select(ctTask => new SeasonLaborCost(ctTask.CropSeasonId!.Value, ctTask.TotalLaborCost))
            .ToListAsync(ct);

        // Batch fetch direct expenses for these seasons
        var expenses = await context.OperationalExpenses.AsNoTracking()
            .Include(oe => oe.RelatedCareTask)
            .Where(oe => (oe.RelatedCropSeasonId != null && seasonIds.Contains(oe.RelatedCropSeasonId.Value))
                         || (oe.RelatedCareTask != null && oe.RelatedCareTask.CropSeasonId != null && seasonIds.Contains(oe.RelatedCareTask.CropSeasonId.Value)))
            .ToListAsync(ct);

        var items = new List<OrchardIndicatorItemResponse>();
        foreach (var cs in pagedSeasons)
        {
            var seasonYield = yieldMap.GetValueOrDefault(cs.Id, 0m);
            var seasonRevenue = revenueMap.GetValueOrDefault(cs.Id, 0m);

            var financials = CalculateSeasonFinancials(cs.Id, seasonRevenue, verifiedResources, laborTasks, expenses);

            var activeStage = cs.Stages?.FirstOrDefault(st => st.Status == CropSeasonStageStatus.Active);
            var currentStageName = activeStage?.SeasonalStage != null
                ? activeStage.SeasonalStage.StageName
                : activeStage?.StageName;

            var metrics = new CurrentSeasonZoneSummaryResponse(
                cs.Id,
                cs.SeasonName,
                cs.ZoneId,
                cs.Zone?.ZoneName ?? string.Empty,
                cs.StartDate,
                cs.EndDate,
                cs.Status.ToString(),
                currentStageName,
                seasonYield,
                seasonRevenue,
                financials.ConsumableCost,
                financials.HasUnknownCost,
                financials.RecordedLabor,
                financials.UnrecordedLaborCount,
                financials.HasUnrecordedLabor,
                financials.DirectExpenses,
                financials.EstimatedCost,
                financials.EstimatedMargin,
                financials.AttributionStatus);

            items.Add(new OrchardIndicatorItemResponse(
                indicator,
                cs.Id,
                cs.SeasonName,
                cs.Status.ToString(),
                cs.StartDate,
                cs.Zone!.ZoneName,
                cs.Variety != null ? cs.Variety.Name : null,
                metrics));
        }

        return new PaginatedList<OrchardIndicatorItemResponse>(items, total, pageNumber, pageSize);
    }

    private static SeasonFinancialSummary CalculateSeasonFinancials(
        Guid seasonId,
        decimal revenue,
        List<SeasonResourceCost> resources,
        List<SeasonLaborCost> labor,
        List<OperationalExpense> expenses,
        decimal cumulativeDirectExpenses = 0m)
    {
        var seasonResources = resources.Where(resource => resource.CropSeasonId == seasonId).ToList();
        var hasUnknownCost = seasonResources.Any(resource => resource.CostBasisAtPosting == null);
        var consumableCost = seasonResources.Where(resource => resource.CostBasisAtPosting != null)
            .Sum(resource => (resource.ActualQuantityUsed ?? 0m) * resource.CostBasisAtPosting!.Value);

        var seasonLabor = labor.Where(task => task.CropSeasonId == seasonId).ToList();
        var unrecordedLaborCount = seasonLabor.Count(task => task.TotalLaborCost == null);
        var recordedLabor = seasonLabor.Where(task => task.TotalLaborCost != null)
            .Sum(task => task.TotalLaborCost!.Value);

        var hasInconsistentAttribution = false;
        decimal directExpenses = 0m;
        foreach (var expense in expenses)
        {
            var explicitSeasonId = expense.RelatedCropSeasonId;
            var taskSeasonId = expense.RelatedCareTask?.CropSeasonId;

            if (explicitSeasonId != null && taskSeasonId != null && explicitSeasonId != taskSeasonId)
            {
                if (explicitSeasonId == seasonId || taskSeasonId == seasonId)
                {
                    hasInconsistentAttribution = true;
                }

                continue;
            }

            if ((explicitSeasonId ?? taskSeasonId) == seasonId)
            {
                directExpenses += expense.Amount;
                cumulativeDirectExpenses += expense.Amount;
            }
        }

        decimal? estimatedCost = hasUnknownCost || hasInconsistentAttribution
            ? null
            : consumableCost + recordedLabor + directExpenses;

        return new SeasonFinancialSummary(
            consumableCost,
            hasUnknownCost,
            recordedLabor,
            unrecordedLaborCount,
            directExpenses,
            cumulativeDirectExpenses,
            hasInconsistentAttribution,
            estimatedCost,
            estimatedCost is { } cost ? revenue - cost : null);
    }

    private sealed record SeasonResourceCost(Guid CropSeasonId, decimal? ActualQuantityUsed, decimal? CostBasisAtPosting);

    private sealed record SeasonLaborCost(Guid CropSeasonId, decimal? TotalLaborCost);

    private readonly record struct SeasonFinancialSummary(
        decimal ConsumableCost,
        bool HasUnknownCost,
        decimal RecordedLabor,
        int UnrecordedLaborCount,
        decimal DirectExpenses,
        decimal CumulativeDirectExpenses,
        bool HasInconsistentAttribution,
        decimal? EstimatedCost,
        decimal? EstimatedMargin)
    {
        public bool HasUnrecordedLabor => UnrecordedLaborCount > 0;

        public string AttributionStatus => HasInconsistentAttribution
            ? "InconsistentAttribution"
            : (HasUnknownCost ? "UnknownConsumableCost" : "Attributed");
    }
}
