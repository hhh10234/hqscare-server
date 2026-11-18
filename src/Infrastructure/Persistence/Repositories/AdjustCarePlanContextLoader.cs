using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class AdjustCarePlanContextLoader(ApplicationDbContext context)
    : IAdjustCarePlanContextLoader
{
    private readonly HashSet<Guid> _loadedAdjustmentIds = [];

    public async Task<Result<AdjustCarePlanContext>> LoadForAdjustmentAsync(
        Guid cropSeasonId,
        Guid ownerId,
        Guid careActionId,
        DateOnly effectiveDate,
        byte[] originalRowVersion,
        int maxPendingToLoad = IAdjustCarePlanContextLoader.BoundedPendingTakeLimit,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        _loadedAdjustmentIds.Clear();

        var season = await context.CropSeasons
            .Include(x => x.BaselineLifecycle)
                .ThenInclude(l => l!.Stages)
                    .ThenInclude(ls => ls.SeasonalStages)
                        .ThenInclude(ss => ss.CareActions)
            .Include(x => x.Zone)
                .ThenInclude(z => z!.MemberOrchard)
            .Include(x => x.CarePlan)
            .Include(x => x.Stages)
                .ThenInclude(s => s.ExpectedCares)
            .FirstOrDefaultAsync(
                x => x.Id == cropSeasonId && x.Zone!.MemberOrchard!.OwnerId == ownerId,
                ct);

        if (season is null)
        {
            return Result.Failure<AdjustCarePlanContext>(CropSeasonErrors.NotFound(cropSeasonId));
        }

        context.Entry(season).Property(x => x.RowVersion).OriginalValue = originalRowVersion;

        var activeStage = season.Stages.FirstOrDefault(s => s.Status == CropSeasonStageStatus.Active);
        var expectedCare = activeStage?.ExpectedCares.FirstOrDefault(e => e.CareActionId == careActionId);

        if (season.CarePlan is null || activeStage is null || expectedCare is null)
        {
            return Result.Success(new AdjustCarePlanContext
            {
                Season = season,
                OwnerId = ownerId,
                ActiveStageId = activeStage?.Id ?? Guid.Empty,
                CareActionId = careActionId,
                EffectiveDate = effectiveDate,
                PendingLoadLimit = maxPendingToLoad
            });
        }

        var targetAdjustments = context.CarePlanAdjustments
            .Where(a => a.SeasonalCarePlanId == season.CarePlan.Id
                     && a.TargetCropSeasonStageId == activeStage.Id
                     && a.CareActionId == careActionId);

        var hasDuplicateForEffectiveDate = await targetAdjustments
            .AnyAsync(a => a.EffectiveDate == effectiveDate, ct);

        var hasAppliedAtOrAfterEffectiveDate = await targetAdjustments
            .AnyAsync(a => a.Status == CarePlanAdjustmentStatus.Applied && a.EffectiveDate >= effectiveDate, ct);

        var hasBlockingFailedPredecessor = await targetAdjustments
            .AnyAsync(a => a.Status == CarePlanAdjustmentStatus.Failed && a.EffectiveDate <= effectiveDate, ct);

        var olderPendingCount = await targetAdjustments
            .CountAsync(a => a.Status == CarePlanAdjustmentStatus.Pending && a.EffectiveDate < effectiveDate, ct);

        var observedOriginalRule = await targetAdjustments
            .AsNoTracking()
            .Where(a => a.EffectiveDate < effectiveDate && a.Status != CarePlanAdjustmentStatus.Superseded)
            .OrderByDescending(a => a.EffectiveDate)
            .ThenByDescending(a => a.Id)
            .Select(a => a.AdjustedRule)
            .FirstOrDefaultAsync(ct);

        var pendingToLoad = await targetAdjustments
            .Where(a => a.Status == CarePlanAdjustmentStatus.Pending && a.EffectiveDate < effectiveDate)
            .OrderBy(a => a.EffectiveDate)
            .ThenBy(a => a.Id)
            .Take(maxPendingToLoad)
            .ToListAsync(ct);

        foreach (var pending in pendingToLoad)
        {
            _loadedAdjustmentIds.Add(pending.Id);
        }

        var latestVerifiedAtUtc = await context.CareTasks
            .AsNoTracking()
            .Where(t => t.CropSeasonId == season.Id
                     && t.CropSeasonStageId == activeStage.Id
                     && t.ExpectedCareId == expectedCare.Id
                     && t.ExpectedCare != null
                     && t.ExpectedCare.CareActionId == careActionId
                     && t.Status == CareTaskStatus.Verified
                     && t.VerifiedAt != null)
            .OrderByDescending(t => t.VerifiedAt)
            .Select(t => t.VerifiedAt)
            .FirstOrDefaultAsync(ct);

        return Result.Success(new AdjustCarePlanContext
        {
            Season = season,
            OwnerId = ownerId,
            ActiveStageId = activeStage.Id,
            CareActionId = careActionId,
            EffectiveDate = effectiveDate,
            PendingLoadLimit = maxPendingToLoad,
            HasDuplicateForEffectiveDate = hasDuplicateForEffectiveDate,
            HasBlockingFailedPredecessor = hasBlockingFailedPredecessor,
            HasAppliedAtOrAfterEffectiveDate = hasAppliedAtOrAfterEffectiveDate,
            OlderPendingCount = olderPendingCount,
            LatestVerifiedAtUtc = latestVerifiedAtUtc,
            ObservedOriginalRule = observedOriginalRule
        });
    }

    public void MarkParentModified(CropSeason season)
    {
        context.Entry(season).Property(x => x.SeasonName).IsModified = true;

        if (season.CarePlan is not null)
        {
            foreach (var adjustment in season.CarePlan.Adjustments)
            {
                if (!_loadedAdjustmentIds.Contains(adjustment.Id))
                {
                    context.Entry(adjustment).State = EntityState.Added;
                }
            }
        }
    }
}
