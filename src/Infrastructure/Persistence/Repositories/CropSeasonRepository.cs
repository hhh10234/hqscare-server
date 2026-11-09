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

    public async Task<CropSeason?> GetWithPlanAndStagesByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.CropSeasons
            .Include(x => x.BaselineLifecycle)
                .ThenInclude(l => l!.Stages)
                    .ThenInclude(ls => ls.SeasonalStages)
                        .ThenInclude(ss => ss.CareActions)
            .Include(x => x.Zone)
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
