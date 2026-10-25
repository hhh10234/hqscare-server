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
