using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CropSeasons;
using System.Transactions;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using AmbientIsolationLevel = System.Transactions.IsolationLevel;
using IsolationLevel = System.Data.IsolationLevel;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class CropSeasonRepository(ApplicationDbContext context, ICurrentUser? actor = null)
    : ICropSeasonRepository, ICropSeasonCloseRepository
{
    private bool Technical => SeasonAuthority.CanManage(actor);
    public async Task<CropSeason?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.CropSeasons
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<CropSeason?> GetWithZoneByIdAsNoTrackingAsync(Guid id, CancellationToken ct = default)
    {
        return await context.CropSeasons
            .AsNoTracking()
            .Include(x => x.Zone)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public Task<CropSeason?> GetForRenameAsync(Guid id, CancellationToken ct = default) =>
        context.CropSeasons
            .AsTracking()
            .Include(season => season.Zone)
                .ThenInclude(zone => zone!.MemberOrchard)
            .SingleOrDefaultAsync(season => season.Id == id, ct);

    public Task<bool> CanChangeSetupAsync(Guid id, CancellationToken ct = default) =>
        context.WithoutLinkedRecords().AnyAsync(season => season.Id == id, ct);

    public void TrackBusinessLink(CropSeason season) =>
        context.Entry(season).Property(value => value.Status).IsModified = true;

    public async Task<CropSeason?> GetWithPlanAndStagesByIdAsync(Guid id, CancellationToken ct = default)
    {
        DetachSeasonGraphIfUnchanged(id);

        return await context.CropSeasons
            .Include(x => x.BaselineLifecycle)
                .ThenInclude(l => l!.Stages)
                    .ThenInclude(ls => ls.SeasonalStages)
                        .ThenInclude(ss => ss.CareActions)
            .Include(x => x.Zone)
                .ThenInclude(z => z!.MemberOrchard)
            .Include(x => x.CarePlan)
                .ThenInclude(p => p!.Adjustments)
            .Include(x => x.Stages)
                .ThenInclude(s => s.ExpectedCares)
            .Include(x => x.Stages)
                .ThenInclude(s => s.Reviews)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<CropSeason?> GetForRoutineCareTaskAsync(
        Guid id, Guid stageId, Guid? expectedCareId, CancellationToken ct = default)
    {
        DetachSeasonGraphIfUnchanged(id);

        // Keep the decision in a single read under the existing stage and season locks.
        var season = context.CropSeasons
            .AsSingleQuery()
            .Where(x => x.Id == id)
            .Include(x => x.Zone)
                .ThenInclude(z => z!.MemberOrchard);

        if (expectedCareId is not { } careId)
        {
            return await season
                .Include(x => x.Stages.Where(s => s.Id == stageId))
                .FirstOrDefaultAsync(ct);
        }

        var actionIds = context.ExpectedCares
            .Where(c => c.Id == careId && c.CropSeasonStageId == stageId)
            .Select(c => c.CareActionId);

        // A care on another stage of this season must still produce the cross-target error.
        return await season
            .Include(x => x.Stages.Where(s => s.Id == stageId || s.ExpectedCares.Any(c => c.Id == careId)))
                .ThenInclude(s => s.ExpectedCares.Where(c => c.Id == careId))
                    .ThenInclude(c => c.CareAction)
                        .ThenInclude(a => a!.SeasonalStage)
                            .ThenInclude(s => s!.LifecycleStage)
            .Include(x => x.CarePlan)
                .ThenInclude(p => p!.Adjustments.Where(a => actionIds.Contains(a.CareActionId)
                    && (a.NewCycleIntervalDays.HasValue || a.NewOneTimeDate.HasValue)))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<CropSeason?> GetForCarePlanApplicationAsync(
        Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        DetachSeasonGraphIfUnchanged(id);

        // Tracking fixes up BaselineLifecycle.Stages when the current stage belongs to that baseline.
        // Keep the existing season stages and cares for Apply's audit.
        var query = context.CropSeasons
            .AsTracking()
            .Where(x => x.Id == id)
            .Include(x => x.Zone)
                .ThenInclude(z => z!.MemberOrchard)
            .Include(x => x.CarePlan)
            .Include(x => x.BaselineLifecycle)
            .Include(x => x.CurrentLifecycleStage)
                .ThenInclude(ls => ls!.SeasonalStages)
                    .ThenInclude(ss => ss.CareActions)
            .Include(x => x.Stages)
                .ThenInclude(s => s.ExpectedCares);

        var season = await LoadCarePlanApplicationGraphAsync(query, ct);

        if (season is not null)
        {
            context.Entry(season).Property(x => x.RowVersion).OriginalValue = originalRowVersion;
        }

        return season;
    }

    private async Task<CropSeason?> LoadCarePlanApplicationGraphAsync(IQueryable<CropSeason> query, CancellationToken ct)
    {
        var database = context.Database;
        if (!database.IsSqlServer())
        {
            return await query.AsSingleQuery().FirstOrDefaultAsync(ct);
        }

        // Keep the protocol and season child collections from multiplying each other in SQL.
        var splitQuery = query.AsSplitQuery();
        if (database.CurrentTransaction is { } currentTransaction)
        {
            // With weaker isolation, related rows can change between split statements.
            var isolation = currentTransaction.GetDbTransaction().IsolationLevel;
            var transactionQuery = isolation is IsolationLevel.Snapshot or IsolationLevel.Serializable
                ? splitQuery : query.AsSingleQuery();
            return await transactionQuery.FirstOrDefaultAsync(ct);
        }

        if ((database.GetEnlistedTransaction() ?? Transaction.Current) is { } ambientTransaction)
        {
            var transactionQuery = ambientTransaction.IsolationLevel is AmbientIsolationLevel.Snapshot or AmbientIsolationLevel.Serializable
                ? splitQuery : query.AsSingleQuery();
            return await transactionQuery.FirstOrDefaultAsync(ct);
        }

        var snapshotState = await database.SqlQueryRaw<int>(
                "SELECT CAST([snapshot_isolation_state] AS int) AS [Value] FROM [sys].[databases] WHERE [database_id] = DB_ID()")
            .FirstOrDefaultAsync(ct);
        if (snapshotState == 1)
        {
            try
            {
                return await ReadCarePlanApplicationGraphAsync(splitQuery, IsolationLevel.Snapshot, ct);
            }
            catch (SqlException ex) when (ex.Number is 3951 or 3952)
            {
                // Snapshot can be disabled before the first user-table read anchors it.
            }
        }

        return await ReadCarePlanApplicationGraphAsync(splitQuery, IsolationLevel.Serializable, ct);
    }

    private async Task<CropSeason?> ReadCarePlanApplicationGraphAsync(
        IQueryable<CropSeason> splitQuery, IsolationLevel isolation, CancellationToken ct)
    {
        // Release the read transaction before the unit of work opens its atomic Apply write transaction.
        await using var transaction = await context.Database.BeginTransactionAsync(isolation, ct);
        var season = await splitQuery.FirstOrDefaultAsync(ct);
        await transaction.CommitAsync(ct);
        return season;
    }

    public async Task<CropSeason?> GetForStageReviewPrecheckAsync(Guid id, CancellationToken ct = default)
    {
        return await context.CropSeasons
            .TagWith("CropSeason StageReview precheck")
            .AsNoTracking()
            .Include(x => x.Zone)
                .ThenInclude(z => z!.MemberOrchard)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<(CropSeason? Season, int PreviousReviewsCount)> GetForStageReviewAsync(
        Guid id, Guid stageId, StageReviewDecision decision, byte[] originalRowVersion, CancellationToken ct = default)
    {
        DetachSeasonGraphIfUnchanged(id);

        // Read the mutation graph and audit count in one statement under the stage lock.
        var query = context.CropSeasons
            .AsTracking()
            .AsSingleQuery()
            .Where(x => x.Id == id)
            .Include(x => x.Zone)
                .ThenInclude(z => z!.MemberOrchard);

        IQueryable<CropSeason> reviewQuery = query
            .TagWith("CropSeason StageReview Keep")
            .Include(x => x.Stages.Where(s => s.Id == stageId));

        if (decision == StageReviewDecision.Transition)
        {
            var nextStageIds =
                from currentStage in context.CropSeasonStages
                where currentStage.Id == stageId && currentStage.CropSeasonId == id
                from nextStage in context.CropSeasonStages
                where nextStage.CropSeasonId == id
                    && nextStage.StageOrder > currentStage.StageOrder
                    && nextStage.Status == CropSeasonStageStatus.NotStarted
                orderby nextStage.StageOrder
                select nextStage.Id;
            var nextStageId = nextStageIds.Take(1);

            // Tracking fixes up the two protocol references only when their FK membership matches.
            reviewQuery = query
                .TagWith("CropSeason StageReview Transition")
                .Include(x => x.BaselineLifecycle)
                .Include(x => x.CurrentLifecycleStage)
                .Include(x => x.Stages.Where(s => s.Id == stageId || nextStageId.Contains(s.Id)))
                    .ThenInclude(s => s.ExpectedCares)
                .Include(x => x.Stages.Where(s => s.Id == stageId || nextStageId.Contains(s.Id)))
                    .ThenInclude(s => s.SeasonalStage)
                        .ThenInclude(s => s!.CareActions);
        }

        var result = await reviewQuery
            .Select(x => new
            {
                Season = x,
                PreviousReviewsCount = x.Stages
                    .Where(s => s.Id == stageId)
                    .Select(s => s.Reviews.Count)
                    .FirstOrDefault()
            })
            .FirstOrDefaultAsync(ct);

        if (result is null)
        {
            return (null, 0);
        }

        context.Entry(result.Season).Property(x => x.RowVersion).OriginalValue = originalRowVersion;
        return (result.Season, result.PreviousReviewsCount);
    }

    public async Task<(byte[] RowVersion, Guid? ActiveStageId)?> GetClosePrecheckAsync(
        Guid id, Guid ownerId, CancellationToken ct = default)
    {
        var result = await context.CropSeasons
            .TagWith("CropSeason Close precheck")
            .AsNoTracking()
            .Where(x => x.Id == id && (Technical ? x.Zone!.MemberOrchard!.OwnerId != null : x.Zone!.MemberOrchard!.OwnerId == ownerId))
            .Select(x => new
            {
                x.RowVersion,
                ActiveStageId = x.Stages.Where(s => s.Status == CropSeasonStageStatus.Active)
                    .Select(s => (Guid?)s.Id)
                    .FirstOrDefault()
            })
            .FirstOrDefaultAsync(ct);

        return result is null ? null : (result.RowVersion, result.ActiveStageId);
    }

    public async Task<(CropSeason? Season, Guid OrchardId, bool HasUnfinishedTasks)> GetForCloseAsync(
        Guid id, Guid ownerId, DateOnly endDate, byte[] originalRowVersion, CancellationToken ct = default)
    {
        DetachSeasonGraphIfUnchanged(id);

        // Read the close aggregate and its task gate in one statement under the stage/season locks.
        var result = await context.CropSeasons
            .TagWith("CropSeason Close locked")
            .AsTracking()
            .AsSingleQuery()
            .Where(x => x.Id == id && (Technical ? x.Zone!.MemberOrchard!.OwnerId != null : x.Zone!.MemberOrchard!.OwnerId == ownerId))
            .Include(x => x.Stages.Where(s => s.Status == CropSeasonStageStatus.Active
                || s.Status == CropSeasonStageStatus.Closed))
                .ThenInclude(s => s.ExpectedCares.Where(c => c.EnforcementLevel == CareEnforcementLevel.Mandatory
                    && c.DueWindowStart <= endDate))
            .Select(x => new
            {
                Season = x,
                OrchardId = x.Zone!.MemberOrchardId,
                HasUnfinishedTasks = context.CareTasks.Any(t => t.CropSeasonId == x.Id
                    && t.Status != CareTaskStatus.Verified
                    && t.Status != CareTaskStatus.PendingScheduling
                    && !(t.Status == CareTaskStatus.Cancelled
                        && t.CancellationReason != null
                        && t.CancellationReason.Trim() != string.Empty))
            })
            .FirstOrDefaultAsync(ct);

        if (result is null)
        {
            return (null, Guid.Empty, false);
        }

        context.Entry(result.Season).Property(x => x.RowVersion).OriginalValue = originalRowVersion;
        return (result.Season, result.OrchardId, result.HasUnfinishedTasks);
    }

    public async Task<CropSeason?> GetWithPlanAndStagesForUpdateAsync(Guid id, byte[] originalRowVersion, CancellationToken ct = default)
    {
        DetachSeasonGraphIfUnchanged(id);

        var season = await context.CropSeasons
            .Include(x => x.BaselineLifecycle)
                .ThenInclude(l => l!.Stages)
                    .ThenInclude(ls => ls.SeasonalStages)
                        .ThenInclude(ss => ss.CareActions)
            .Include(x => x.Zone)
                .ThenInclude(z => z!.MemberOrchard)
            .Include(x => x.CarePlan)
                .ThenInclude(p => p!.Adjustments)
            .Include(x => x.Stages)
                .ThenInclude(s => s.ExpectedCares)
            .Include(x => x.Stages)
                .ThenInclude(s => s.Reviews)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        if (season is not null)
        {
            context.Entry(season).Property(x => x.RowVersion).OriginalValue = originalRowVersion;
        }

        return season;
    }

    public void TrackNewCarePlan(CropSeason season, SeasonalCarePlan plan, IReadOnlyList<CropSeasonStage> newStages)
    {
        context.Entry(season).Property(x => x.SeasonName).IsModified = true;

        context.Entry(plan).State = EntityState.Added;

        foreach (var stage in newStages)
        {
            context.Entry(stage).State = EntityState.Added;

            foreach (var care in stage.ExpectedCares)
            {
                context.Entry(care).State = EntityState.Added;
            }
        }
    }

    public void TrackStageReview(
        CropSeason season,
        CropSeasonStage currentStage,
        StageReview review,
        CropSeasonStage? nextActivatedStage,
        IReadOnlyList<ExpectedCare> newExpectedCares)
    {
        context.Entry(season).Property(x => x.SeasonName).IsModified = true;

        if (context.Entry(currentStage).State == EntityState.Detached)
        {
            context.Attach(currentStage);
        }

        if (nextActivatedStage is not null)
        {
            context.Entry(currentStage).State = EntityState.Modified;
            context.Entry(nextActivatedStage).State = EntityState.Modified;
        }

        context.Entry(review).State = EntityState.Added;

        foreach (var expectedCare in newExpectedCares)
        {
            context.Entry(expectedCare).State = EntityState.Added;
        }
    }

    private void DetachSeasonGraphIfUnchanged(Guid cropSeasonId)
    {
        var seasonEntry = context.ChangeTracker.Entries<CropSeason>()
            .FirstOrDefault(e => e.Entity.Id == cropSeasonId);
        if (seasonEntry is null || seasonEntry.State != EntityState.Unchanged)
        {
            return;
        }

        var stageIds = context.ChangeTracker.Entries<CropSeasonStage>()
            .Where(e => e.Entity.CropSeasonId == cropSeasonId)
            .Select(e => e.Entity.Id)
            .ToHashSet();

        List<Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry> entriesToDetach = [];
        entriesToDetach.AddRange(context.ChangeTracker.Entries<ExpectedCare>().Where(e => stageIds.Contains(e.Entity.CropSeasonStageId)));
        entriesToDetach.AddRange(context.ChangeTracker.Entries<StageReview>().Where(e => stageIds.Contains(e.Entity.CropSeasonStageId)));
        entriesToDetach.AddRange(context.ChangeTracker.Entries<CropSeasonStage>().Where(e => e.Entity.CropSeasonId == cropSeasonId));
        entriesToDetach.AddRange(context.ChangeTracker.Entries<SeasonalCarePlan>().Where(e => e.Entity.CropSeasonId == cropSeasonId));
        entriesToDetach.Add(seasonEntry);

        if (entriesToDetach.Any(e => e.State != EntityState.Unchanged))
        {
            return;
        }

        foreach (var entry in entriesToDetach)
        {
            entry.State = EntityState.Detached;
        }
    }

    public async Task<CropSeason?> GetActiveByZoneAndVarietyAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default)
    {
        return await context.CropSeasons
            .Include(x => x.CarePlan)
            .Include(x => x.Stages)
            .FirstOrDefaultAsync(x => x.ZoneId == zoneId && x.VarietyId == varietyId && x.Status == CropSeasonStatus.Active, ct);
    }

    public async Task<bool> HasActiveSeasonAsync(Guid zoneId, Guid varietyId, CancellationToken ct = default)
    {
        return await context.CropSeasons
            .AnyAsync(x => x.ZoneId == zoneId && x.VarietyId == varietyId && x.Status == CropSeasonStatus.Active, ct);
    }

    public async Task<CropSeason?> GetWithPlanAndStagesByAdjustmentIdAsync(Guid adjustmentId, CancellationToken ct = default)
    {
        var target = await context.CarePlanAdjustments
            .AsNoTracking()
            .Where(a => a.Id == adjustmentId && a.SeasonalCarePlan != null)
            .Select(a => new
            {
                a.SeasonalCarePlan!.CropSeasonId,
                a.TargetCropSeasonStageId,
                a.CareActionId
            })
            .FirstOrDefaultAsync(ct);

        if (target is null)
        {
            return null;
        }

        DetachSeasonGraphIfUnchanged(target.CropSeasonId);

        IQueryable<CropSeason> query = context.CropSeasons
            .Where(x => x.Id == target.CropSeasonId)
            .Include(x => x.BaselineLifecycle)
                .ThenInclude(l => l!.Stages)
                    .ThenInclude(ls => ls.SeasonalStages)
                        .ThenInclude(ss => ss.CareActions.Where(a => a.Id == target.CareActionId))
            .Include(x => x.Zone)
                .ThenInclude(z => z!.MemberOrchard)
            .Include(x => x.CarePlan)
                .ThenInclude(p => p!.Adjustments.Where(a =>
                    a.Id == adjustmentId
                    || (a.TargetCropSeasonStageId == target.TargetCropSeasonStageId
                        && a.CareActionId == target.CareActionId
                        && (a.Status == CarePlanAdjustmentStatus.Pending
                            || a.Status == CarePlanAdjustmentStatus.Failed))))
            .Include(x => x.Stages)
                .ThenInclude(s => s.ExpectedCares.Where(e => e.CareActionId == target.CareActionId));

        if (context.Database.IsSqlServer())
        {
            query = query.AsSplitQuery();
        }

        return await query.FirstOrDefaultAsync(ct);
    }

    public Task<Guid?> GetSeasonIdByAdjustmentIdAsync(Guid adjustmentId, CancellationToken ct = default)
        => context.CarePlanAdjustments.AsNoTracking()
            .Where(a => a.Id == adjustmentId && a.SeasonalCarePlan != null)
            .Select(a => (Guid?)a.SeasonalCarePlan!.CropSeasonId)
            .FirstOrDefaultAsync(ct);

    public void MarkAdjustmentReviewed(CropSeason season)
        => context.Entry(season).Property(x => x.SeasonName).IsModified = true;

    public async Task<ExpectedCare?> GetExpectedCareByIdAsync(Guid expectedCareId, CancellationToken ct = default)
    {
        return await context.ExpectedCares
            .Include(ec => ec.CareAction)
            .FirstOrDefaultAsync(ec => ec.Id == expectedCareId, ct);
    }

    public async Task AddAsync(CropSeason cropSeason, CancellationToken ct = default)
    {
        await context.CropSeasons.AddAsync(cropSeason, ct);
    }
}
