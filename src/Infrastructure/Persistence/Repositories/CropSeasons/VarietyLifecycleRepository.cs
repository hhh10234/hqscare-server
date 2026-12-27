using HQSCare.Domain.Entities;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Application.Features.VarietyLifecycles.Common;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class VarietyLifecycleRepository(ApplicationDbContext context, OrchardProtocolRollout? rollout = null)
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

    public Task<bool> IsVisibleToOrchardAsync(Guid id, Guid orchardId, CancellationToken ct) =>
        EffectiveProtocolQuery.Visible(context, rollout?.Enabled == true, orchardId)
            .AnyAsync(protocol => protocol.Id == id, ct);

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

    public Task<bool> HasOtherPublishedVersionOnOrAfterAsync(Guid varietyId, Guid id, DateOnly effectiveDate, CancellationToken ct) =>
        context.VarietyLifecycles.AnyAsync(protocol => protocol.VarietyId == varietyId && protocol.Id != id
            && protocol.Status == ProtocolLifecycleStatus.Published && protocol.EffectiveDate >= effectiveDate, ct);

    public async Task<Result> CheckCurrentForOrchardAsync(VarietyLifecycle protocol, Guid orchardId, DateOnly today, CancellationToken ct)
    {
        if (rollout?.Enabled == true || await EffectiveProtocolQuery.FinalVarieties(context).ContainsAsync(protocol.VarietyId, ct))
        {
            if (await EffectiveProtocolQuery.ScopeBlocks(context, today)
                .AnyAsync(scope => scope.VarietyId == protocol.VarietyId && scope.MemberOrchardId == orchardId, ct))
            {
                return Result.Failure(CropSeasonErrors.ProtocolScopeExcluded);
            }

            if (await EffectiveProtocolQuery.ScopedConflicts(context, today, orchardId)
                .AnyAsync(candidate => candidate.VarietyId == protocol.VarietyId, ct))
            {
                return Result.Failure(VarietyLifecycleErrors.ScopeConflict);
            }

            return await EffectiveProtocolQuery.ScopedCurrent(context, today, orchardId).AnyAsync(candidate => candidate.Id == protocol.Id, ct)
                ? Result.Success()
                : Result.Failure(CropSeasonErrors.ProtocolNotEffective);
        }

        var protocols = context.VarietyLifecycles.AsNoTracking().Where(candidate => candidate.VarietyId == protocol.VarietyId);
        if (await EffectiveProtocolQuery.DeliveredTo(EffectiveProtocolQuery.Conflicts(protocols, today), orchardId).AnyAsync(ct))
        {
            return Result.Failure(VarietyLifecycleErrors.ScopeConflict);
        }

        var current = EffectiveProtocolQuery.DeliveredTo(EffectiveProtocolQuery.Current(protocols, today), orchardId);
        return await current.AnyAsync(candidate => candidate.Id == protocol.Id, ct)
            ? Result.Success()
            : Result.Failure(CropSeasonErrors.ProtocolNotEffective);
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
                || context.ProtocolOrchardScopes.Any(scope => scope.VarietyLifecycleId == id && scope.State != ProtocolOrchardScopeState.Proposed)
                || context.VarietyLifecycles.Any(candidate => candidate.BaseLifecycleId == id)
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
