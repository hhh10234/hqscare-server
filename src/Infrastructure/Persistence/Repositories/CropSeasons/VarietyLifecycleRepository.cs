using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class VarietyLifecycleRepository(ApplicationDbContext context)
    : IVarietyLifecycleRepository
{
    public async Task<VarietyLifecycle?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.VarietyLifecycles
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<VarietyLifecycle?> GetWithStagesByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.VarietyLifecycles
            .Include(x => x.Stages)
                .ThenInclude(s => s.SeasonalStages)
                    .ThenInclude(ss => ss.CareActions)
                        .ThenInclude(ca => ca.DefaultInputProduct)
            .Include(x => x.Adoptions)
            .FirstOrDefaultAsync(x => x.Id == id, ct);
    }

    public async Task<VarietyLifecycle?> GetCurrentByVarietyAsync(Guid varietyId, CancellationToken ct = default)
    {
        return await context.VarietyLifecycles
            .Include(x => x.Stages)
                .ThenInclude(s => s.SeasonalStages)
                    .ThenInclude(ss => ss.CareActions)
                        .ThenInclude(ca => ca.DefaultInputProduct)
            .Include(x => x.Adoptions)
            .FirstOrDefaultAsync(x => x.VarietyId == varietyId && x.IsCurrent, ct);
    }

    public async Task<bool> ExistsByVarietyAsync(Guid varietyId, CancellationToken ct = default)
    {
        return await context.VarietyLifecycles
            .AnyAsync(x => x.VarietyId == varietyId && x.Status != ProtocolLifecycleStatus.Retired, ct);
    }

    public async Task<bool> ExistsVersionAsync(Guid varietyId, int version, CancellationToken ct = default)
    {
        return await context.VarietyLifecycles
            .AnyAsync(x => x.VarietyId == varietyId && x.Version == version, ct);
    }

    public async Task<IReadOnlyList<VarietyLifecycle>> GetDueScheduledVersionsAsync(DateOnly todayInVietnam, CancellationToken ct = default)
    {
        return await context.VarietyLifecycles
            .Where(x => x.Status == ProtocolLifecycleStatus.Published && !x.IsCurrent && x.EffectiveDate <= todayInVietnam)
            .OrderBy(x => x.EffectiveDate)
            .ThenBy(x => x.Version)
            .ToListAsync(ct);
    }

    public async Task AddAsync(VarietyLifecycle lifecycle, CancellationToken ct = default)
    {
        await context.VarietyLifecycles.AddAsync(lifecycle, ct);
    }

    public void TrackDraftStageReplacement(VarietyLifecycle lifecycle)
    {
        // Draft stage replacements use new, already assigned IDs. Track the graph as inserts.
        context.LifecycleStages.AddRange(lifecycle.Stages);

        // A stage-only edit must still check and advance the aggregate's row version.
        context.Entry(lifecycle).Property(x => x.ProtocolName).IsModified = true;
    }

    public void SetOriginalRowVersion(VarietyLifecycle lifecycle, byte[] rowVersion)
    {
        context.Entry(lifecycle).Property(x => x.RowVersion).OriginalValue = rowVersion;
    }

    public Task<bool> HasBusinessReferencesAsync(Guid id, CancellationToken ct) =>
        context.VarietyLifecycles.AnyAsync(protocol => protocol.Id == id
            && (protocol.Adoptions.Any()
                || context.CropSeasons.Any(season => season.BaselineLifecycleId == id
                    || season.CurrentLifecycleStage!.VarietyLifecycleId == id
                    || season.InitialSeasonalStage!.LifecycleStage!.VarietyLifecycleId == id)
                || context.Set<SeasonalCarePlan>().Any(plan => plan.VarietyLifecycleId == id)
                || context.CropSeasonStages.Any(stage => stage.SeasonalStage!.LifecycleStage!.VarietyLifecycleId == id)
                || context.InspectionResults.Any(inspection => inspection.PlannedCareAction!.SeasonalStage!.LifecycleStage!.VarietyLifecycleId == id)
                || context.Set<ExpectedCare>().Any(care => care.CareAction!.SeasonalStage!.LifecycleStage!.VarietyLifecycleId == id)
                || context.Set<CarePlanAdjustment>().Any(adjustment => adjustment.CareAction!.SeasonalStage!.LifecycleStage!.VarietyLifecycleId == id)), ct);

    public void RemoveDraft(VarietyLifecycle lifecycle) => context.VarietyLifecycles.Remove(lifecycle);
}
