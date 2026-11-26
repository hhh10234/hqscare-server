using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class CropSeasonRepository(ApplicationDbContext context)
    : ICropSeasonRepository
{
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

    public async Task AddAsync(CropSeason cropSeason, CancellationToken ct = default)
    {
        await context.CropSeasons.AddAsync(cropSeason, ct);
    }
}
