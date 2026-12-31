using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;
using HQSCare.Application.Features.CropSeasons.Common;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class AdjustCarePlanContextLoader(ApplicationDbContext context, ICurrentUser? actor = null)
    : IAdjustCarePlanContextLoader
{
    private bool Technical => SeasonAuthority.CanManage(actor);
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

        // Both branches only need the requested action. Keep their reads in one statement
        // so the tracked aggregate is materialized without multiplying unrelated actions.
        var season = await context.CropSeasons
            .AsSingleQuery()
            .Include(x => x.BaselineLifecycle)
                .ThenInclude(l => l!.Stages)
                    .ThenInclude(ls => ls.SeasonalStages)
                        .ThenInclude(ss => ss.CareActions.Where(a => a.Id == careActionId))
            .Include(x => x.Zone)
                .ThenInclude(z => z!.MemberOrchard)
            .Include(x => x.CarePlan)
            .Include(x => x.Stages)
                .ThenInclude(s => s.ExpectedCares.Where(e => e.CareActionId == careActionId))
            .FirstOrDefaultAsync(
                x => x.Id == cropSeasonId && (Technical ? x.Zone!.MemberOrchard!.OwnerId != null : x.Zone!.MemberOrchard!.OwnerId == ownerId),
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
                OwnerId = season.Zone!.MemberOrchard!.OwnerId!.Value,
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

        var hasPendingExceptionReview = await targetAdjustments
            .AnyAsync(a => a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.PendingExceptionReview, ct);

        var hasPendingForEffectiveDate = await targetAdjustments
            .AnyAsync(a => a.ApprovalStatus != CarePlanAdjustmentApprovalStatus.Rejected
                        && a.Status == CarePlanAdjustmentStatus.Pending
                        && a.EffectiveDate == effectiveDate, ct);

        var hasAppliedAfterEffectiveDate = await targetAdjustments
            .AnyAsync(a => a.ApprovalStatus != CarePlanAdjustmentApprovalStatus.Rejected
                        && a.Status == CarePlanAdjustmentStatus.Applied
                        && a.EffectiveDate > effectiveDate, ct);

        var hasBlockingFailedPredecessor = await targetAdjustments
            .AnyAsync(a => a.ApprovalStatus != CarePlanAdjustmentApprovalStatus.Rejected
                        && a.Status == CarePlanAdjustmentStatus.Failed
                        && a.EffectiveDate <= effectiveDate, ct);

        var olderPendingCount = await targetAdjustments
            .CountAsync(a => a.Status == CarePlanAdjustmentStatus.Pending
                          && (a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.AutoApproved
                              || a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.ApprovedException)
                          && a.EffectiveDate < effectiveDate, ct);

        var observedOriginalRule = await targetAdjustments
            .AsNoTracking()
            .Where(a => a.EffectiveDate <= effectiveDate && a.Status != CarePlanAdjustmentStatus.Superseded
                     && a.ApprovalStatus != CarePlanAdjustmentApprovalStatus.Rejected)
            .OrderByDescending(a => a.EffectiveDate)
            .ThenByDescending(a => a.AppliedAt)
            .ThenByDescending(a => EF.Property<DateTimeOffset>(a, "CreatedAt"))
            .ThenByDescending(a => a.Id)
            .Select(a => a.AdjustedRule)
            .FirstOrDefaultAsync(ct);

        var pendingToLoad = await targetAdjustments
            .Where(a => a.Status == CarePlanAdjustmentStatus.Pending
                     && (a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.AutoApproved
                         || a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.ApprovedException)
                     && a.EffectiveDate < effectiveDate)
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
            OwnerId = season.Zone!.MemberOrchard!.OwnerId!.Value,
            ActiveStageId = activeStage.Id,
            CareActionId = careActionId,
            EffectiveDate = effectiveDate,
            PendingLoadLimit = maxPendingToLoad,
            HasPendingForEffectiveDate = hasPendingForEffectiveDate,
            HasBlockingFailedPredecessor = hasBlockingFailedPredecessor,
            HasAppliedAfterEffectiveDate = hasAppliedAfterEffectiveDate,
            HasPendingExceptionReview = hasPendingExceptionReview,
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
