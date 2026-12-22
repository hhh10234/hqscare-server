using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Services;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HQSCare.Infrastructure.BackgroundJobs;

internal interface ISeasonalCarePlanAdjustmentExecutionHook
{
    Task BeforeSaveAdjustmentAsync(Guid adjustmentId, Guid cropSeasonId, CancellationToken ct);
}

internal interface ISeasonalCarePlanAdjustmentCycleExecutor
{
    Task<Guid> ExecuteCycleAsync(Guid lastProcessedSeasonId, CancellationToken stoppingToken);
}

internal sealed class SeasonalCarePlanAdjustmentCycleExecutor(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<SeasonalCarePlanAdjustmentCycleExecutor> logger,
    ISeasonalCarePlanAdjustmentExecutionHook? executionHook = null)
    : ISeasonalCarePlanAdjustmentCycleExecutor
{
    public async Task<Guid> ExecuteCycleAsync(Guid lastProcessedSeasonId, CancellationToken stoppingToken)
    {
        if (stoppingToken.IsCancellationRequested)
        {
            return lastProcessedSeasonId;
        }

        var nowUtc = timeProvider.GetUtcNow();
        var todayVn = timeProvider.GetVietnamToday();

        List<Guid> seasonIds;
        await using (var readScope = scopeFactory.CreateAsyncScope())
        {
            var readContext = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            seasonIds = await readContext.CropSeasons
                .AsNoTracking()
                .Where(s => s.Id.CompareTo(lastProcessedSeasonId) > 0
                         && s.CarePlan != null
                         && s.CarePlan.Adjustments.Any(a =>
                             a.Status == CarePlanAdjustmentStatus.Pending
                             && (a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.AutoApproved
                                 || a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.ApprovedException)
                             && a.EffectiveDate <= todayVn
                             && (a.NextAttemptAt == null || a.NextAttemptAt <= nowUtc)
                             && (s.Status != CropSeasonStatus.Active
                                 || !s.CarePlan.Adjustments.Any(f =>
                                     f.TargetCropSeasonStageId == a.TargetCropSeasonStageId
                                     && f.CareActionId == a.CareActionId
                                     && f.Status == CarePlanAdjustmentStatus.Failed
                                     && f.EffectiveDate <= a.EffectiveDate))))
                .OrderBy(s => s.Id)
                .Select(s => s.Id)
                .Take(SeasonalCarePlanEffectiveAdjustmentProcessor.BatchSize)
                .ToListAsync(stoppingToken);
        }

        var processedAdjustments = 0;
        Guid? lastCompletedSeasonId = null;

        for (var i = 0; i < seasonIds.Count; i++)
        {
            if (stoppingToken.IsCancellationRequested
                || processedAdjustments >= SeasonalCarePlanEffectiveAdjustmentProcessor.MaxAdjustmentsPerCycle)
            {
                return SeasonalCarePlanEffectiveAdjustmentProcessor.ResolveNextPageCursor(
                    seasonIds,
                    SeasonalCarePlanEffectiveAdjustmentProcessor.BatchSize,
                    lastProcessedSeasonId,
                    lastCompletedSeasonId,
                    stoppedEarlyOrIncomplete: true);
            }

            var seasonId = seasonIds[i];
            var remainingBudget = SeasonalCarePlanEffectiveAdjustmentProcessor.MaxAdjustmentsPerCycle - processedAdjustments;
            var seasonResult = await ProcessSeasonAsync(seasonId, todayVn, nowUtc, remainingBudget, stoppingToken);
            processedAdjustments += seasonResult.ExecutedCount;

            if (seasonResult.ConcurrencyConflict || seasonResult.YieldRequested || seasonResult.HasMoreDueInSeason)
            {
                return SeasonalCarePlanEffectiveAdjustmentProcessor.ResolveNextPageCursor(
                    seasonIds,
                    SeasonalCarePlanEffectiveAdjustmentProcessor.BatchSize,
                    lastProcessedSeasonId,
                    lastCompletedSeasonId,
                    stoppedEarlyOrIncomplete: true);
            }

            lastCompletedSeasonId = seasonId;

            var moreSeasonsRemainInPage = i + 1 < seasonIds.Count;
            if (moreSeasonsRemainInPage
                && (stoppingToken.IsCancellationRequested
                    || processedAdjustments >= SeasonalCarePlanEffectiveAdjustmentProcessor.MaxAdjustmentsPerCycle))
            {
                return SeasonalCarePlanEffectiveAdjustmentProcessor.ResolveNextPageCursor(
                    seasonIds,
                    SeasonalCarePlanEffectiveAdjustmentProcessor.BatchSize,
                    lastProcessedSeasonId,
                    lastCompletedSeasonId,
                    stoppedEarlyOrIncomplete: true);
            }
        }

        return SeasonalCarePlanEffectiveAdjustmentProcessor.ResolveNextPageCursor(
            seasonIds,
            SeasonalCarePlanEffectiveAdjustmentProcessor.BatchSize,
            lastProcessedSeasonId,
            lastCompletedSeasonId,
            stoppedEarlyOrIncomplete: false);
    }

    private async Task<SeasonProcessResult> ProcessSeasonAsync(
        Guid seasonId,
        DateOnly todayVn,
        DateTimeOffset nowUtc,
        int remainingBudget,
        CancellationToken cycleToken)
    {
        if (cycleToken.IsCancellationRequested || remainingBudget <= 0)
        {
            return new SeasonProcessResult(0, HasMoreDueInSeason: true, ConcurrencyConflict: false, YieldRequested: cycleToken.IsCancellationRequested);
        }

        List<Guid> dueAdjustmentIds;
        try
        {
            await using var readScope = scopeFactory.CreateAsyncScope();
            var readContext = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            dueAdjustmentIds = await readContext.CarePlanAdjustments
                .AsNoTracking()
                .Where(a => a.SeasonalCarePlan != null
                         && a.SeasonalCarePlan.CropSeasonId == seasonId
                         && a.Status == CarePlanAdjustmentStatus.Pending
                         && (a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.AutoApproved
                             || a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.ApprovedException)
                         && a.EffectiveDate <= todayVn
                         && (a.NextAttemptAt == null || a.NextAttemptAt <= nowUtc)
                         && (a.SeasonalCarePlan.CropSeason!.Status != CropSeasonStatus.Active
                             || !a.SeasonalCarePlan.Adjustments.Any(f =>
                                 f.TargetCropSeasonStageId == a.TargetCropSeasonStageId
                                 && f.CareActionId == a.CareActionId
                                 && f.Status == CarePlanAdjustmentStatus.Failed
                                 && f.EffectiveDate <= a.EffectiveDate)))
                .OrderBy(a => a.EffectiveDate)
                .ThenBy(a => a.Id)
                .Select(a => a.Id)
                .Take(remainingBudget + 1)
                .ToListAsync(cycleToken);
        }
        catch (OperationCanceledException) when (cycleToken.IsCancellationRequested)
        {
            return new SeasonProcessResult(0, HasMoreDueInSeason: true, ConcurrencyConflict: false, YieldRequested: true);
        }

        var hasMoreDueInSeason = dueAdjustmentIds.Count > remainingBudget;
        var toProcessCount = Math.Min(dueAdjustmentIds.Count, remainingBudget);
        var executedCount = 0;

        for (var i = 0; i < toProcessCount; i++)
        {
            if (cycleToken.IsCancellationRequested)
            {
                return new SeasonProcessResult(executedCount, HasMoreDueInSeason: true, ConcurrencyConflict: false, YieldRequested: true);
            }

            var outcome = await ProcessSingleAdjustmentAsync(seasonId, dueAdjustmentIds[i], todayVn, nowUtc, cycleToken);
            switch (outcome)
            {
                case AdjustmentProcessOutcome.Processed:
                case AdjustmentProcessOutcome.Quarantined:
                    executedCount++;
                    break;
                case AdjustmentProcessOutcome.ConcurrencyConflict:
                    return new SeasonProcessResult(executedCount, HasMoreDueInSeason: true, ConcurrencyConflict: true, YieldRequested: false);
                case AdjustmentProcessOutcome.YieldRequested:
                    return new SeasonProcessResult(executedCount, HasMoreDueInSeason: true, ConcurrencyConflict: false, YieldRequested: true);
            }
        }

        return new SeasonProcessResult(executedCount, hasMoreDueInSeason, ConcurrencyConflict: false, YieldRequested: false);
    }

    private async Task<AdjustmentProcessOutcome> ProcessSingleAdjustmentAsync(
        Guid seasonId,
        Guid adjustmentId,
        DateOnly todayVn,
        DateTimeOffset nowUtc,
        CancellationToken cycleToken)
    {
        try
        {
            await using var itemScope = scopeFactory.CreateAsyncScope();
            var itemContext = itemScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var hook = executionHook ?? itemScope.ServiceProvider.GetService<ISeasonalCarePlanAdjustmentExecutionHook>();

            var targetInfo = await itemContext.CarePlanAdjustments
                .AsNoTracking()
                .Where(a => a.Id == adjustmentId)
                .Select(a => new
                {
                    a.TargetCropSeasonStageId,
                    a.CareActionId,
                    a.Status,
                    a.ApprovalStatus,
                    a.EffectiveDate,
                    a.NextAttemptAt,
                    SeasonRowVersion = a.SeasonalCarePlan!.CropSeason!.RowVersion
                })
                .FirstOrDefaultAsync(cycleToken);

            if (targetInfo is null
                || targetInfo.Status != CarePlanAdjustmentStatus.Pending
                || (targetInfo.ApprovalStatus != CarePlanAdjustmentApprovalStatus.AutoApproved
                    && targetInfo.ApprovalStatus != CarePlanAdjustmentApprovalStatus.ApprovedException)
                || targetInfo.EffectiveDate > todayVn
                || (targetInfo.NextAttemptAt.HasValue && targetInfo.NextAttemptAt.Value > nowUtc))
            {
                return AdjustmentProcessOutcome.Skipped;
            }

            if (hook is not null)
            {
                await hook.BeforeSaveAdjustmentAsync(adjustmentId, seasonId, cycleToken);
            }

            var transactionManager = itemScope.ServiceProvider.GetRequiredService<IPublicationTransactionManager>();
            await using var transaction = await transactionManager.BeginPhiScopeAsync(seasonId, cycleToken);
            var targetStageId = targetInfo.TargetCropSeasonStageId;
            var targetCareActionId = targetInfo.CareActionId;

            IQueryable<CropSeason> seasonQuery = itemContext.CropSeasons
                .Where(x => x.Id == seasonId)
                .Include(x => x.BaselineLifecycle)
                    .ThenInclude(l => l!.Stages)
                        .ThenInclude(ls => ls.SeasonalStages)
                            .ThenInclude(ss => ss.CareActions.Where(a => a.Id == targetCareActionId))
                .Include(x => x.CarePlan)
                    .ThenInclude(p => p!.Adjustments.Where(a =>
                        a.TargetCropSeasonStageId == targetStageId
                        && a.CareActionId == targetCareActionId
                        && (a.Status == CarePlanAdjustmentStatus.Pending
                            || a.Status == CarePlanAdjustmentStatus.Failed)))
                .Include(x => x.Stages)
                    .ThenInclude(s => s.ExpectedCares.Where(e => e.CareActionId == targetCareActionId));

            if (itemContext.Database.IsSqlServer())
            {
                seasonQuery = seasonQuery.AsSplitQuery();
            }

            var season = await seasonQuery.FirstOrDefaultAsync(cycleToken);

            if (season is null || season.CarePlan is null)
            {
                return AdjustmentProcessOutcome.Skipped;
            }

            if (!season.RowVersion.AsSpan().SequenceEqual(targetInfo.SeasonRowVersion))
            {
                return AdjustmentProcessOutcome.ConcurrencyConflict;
            }

            var adjustment = season.CarePlan.Adjustments.FirstOrDefault(a => a.Id == adjustmentId);
            if (adjustment is null
                || adjustment.Status != CarePlanAdjustmentStatus.Pending
                || (adjustment.ApprovalStatus != CarePlanAdjustmentApprovalStatus.AutoApproved
                    && adjustment.ApprovalStatus != CarePlanAdjustmentApprovalStatus.ApprovedException)
                || adjustment.EffectiveDate > todayVn
                || (adjustment.NextAttemptAt.HasValue && adjustment.NextAttemptAt.Value > nowUtc))
            {
                return AdjustmentProcessOutcome.Skipped;
            }

            var activeStage = season.Stages.FirstOrDefault(s => s.Status == CropSeasonStageStatus.Active);
            var targetCare = activeStage?.Id == adjustment.TargetCropSeasonStageId
                ? activeStage.ExpectedCares.FirstOrDefault(care => care.CareActionId == adjustment.CareActionId)
                : null;
            var priorComplianceStatus = targetCare?.ComplianceStatus;

            var oldValues = JsonSerializer.Serialize(new
            {
                adjustmentId = adjustment.Id,
                status = adjustment.Status.ToString(),
                originalRule = adjustment.OriginalRule,
                expectedDate = targetCare?.ExpectedDate,
                complianceStatus = priorComplianceStatus?.ToString(),
                appliedExpectedDate = adjustment.AppliedExpectedDate,
                anchorVerifiedDate = adjustment.AnchorVerifiedDate
            });

            Result applyResult;
            if (season.Status != CropSeasonStatus.Active)
            {
                applyResult = season.SupersedePendingAdjustment(
                    adjustment.Id,
                    SeasonalCarePlanEffectiveAdjustmentProcessor.ClosedSeasonSupersedeReason);
            }
            else
            {
                var hasFailedPredecessor = season.CarePlan.Adjustments.Any(a =>
                    a.TargetCropSeasonStageId == adjustment.TargetCropSeasonStageId
                    && a.CareActionId == adjustment.CareActionId
                    && a.Status == CarePlanAdjustmentStatus.Failed
                    && a.EffectiveDate <= adjustment.EffectiveDate);
                if (hasFailedPredecessor)
                {
                    return AdjustmentProcessOutcome.Skipped;
                }

                var hasOlderDuePending = season.CarePlan.Adjustments.Any(a =>
                    a.Id != adjustment.Id
                    && a.TargetCropSeasonStageId == adjustment.TargetCropSeasonStageId
                    && a.CareActionId == adjustment.CareActionId
                    && a.Status == CarePlanAdjustmentStatus.Pending
                    && a.EffectiveDate <= todayVn
                    && (a.EffectiveDate < adjustment.EffectiveDate
                        || (a.EffectiveDate == adjustment.EffectiveDate && a.Id.CompareTo(adjustment.Id) < 0)));
                if (hasOlderDuePending)
                {
                    return AdjustmentProcessOutcome.Skipped;
                }

                if (activeStage is not null
                    && adjustment.TargetCropSeasonStageId == activeStage.Id
                    && adjustment.NewOneTimeDate.HasValue
                    && SeasonalCarePlanEffectiveAdjustmentProcessor.IsOneTimeDateOutOfActiveSeasonBounds(
                        adjustment.NewOneTimeDate.Value,
                        activeStage.StartDate,
                        season.EndDate))
                {
                    applyResult = season.SupersedePendingAdjustment(
                        adjustment.Id,
                        SeasonalCarePlanEffectiveAdjustmentProcessor.OneTimeOutOfBoundsSupersedeReason);
                }
                else
                {
                    DateOnly? lastTaskVerifiedDate = null;
                    if (activeStage is not null && adjustment.TargetCropSeasonStageId == activeStage.Id)
                    {
                        var expectedCare = activeStage.ExpectedCares.FirstOrDefault(e => e.CareActionId == adjustment.CareActionId);
                        if (expectedCare is not null)
                        {
                            var latestVerifiedAtUtc = await itemContext.CareTasks
                                .AsNoTracking()
                                .Where(t => t.CropSeasonId == season.Id
                                         && t.CropSeasonStageId == activeStage.Id
                                         && t.ExpectedCareId == expectedCare.Id
                                         && t.ExpectedCare != null
                                         && t.ExpectedCare.CareActionId == adjustment.CareActionId
                                         && t.Status == CareTaskStatus.Verified
                                         && t.VerifiedAt != null)
                                .OrderByDescending(t => t.VerifiedAt)
                                .Select(t => t.VerifiedAt)
                                .FirstOrDefaultAsync(cycleToken);

                            if (latestVerifiedAtUtc.HasValue)
                            {
                                lastTaskVerifiedDate = SeasonalCarePlanEffectiveAdjustmentProcessor.ToVietnamDate(latestVerifiedAtUtc.Value);
                            }
                        }
                    }

                    PhiScheduleBasis? phiBasis = null;
                    var action = PhiScheduleEvidence.FindAction(season, adjustment.CareActionId);
                    if (activeStage?.Id == adjustment.TargetCropSeasonStageId && targetCare is not null
                        && action is not null && PhiScheduleRules.RequiresReview(action)
                        && PhiScheduleRules.ProposedDate(activeStage, targetCare, adjustment.NewCycleIntervalDays,
                            adjustment.NewOneTimeDate, lastTaskVerifiedDate) is { } proposed)
                    {
                        var phiEvidence = itemScope.ServiceProvider.GetRequiredService<PhiScheduleEvidence>();
                        phiBasis = await phiEvidence.ReadAsync(season, action, [proposed], cycleToken);
                    }

                    applyResult = season.ApplyEffectiveAdjustment(
                        adjustment.Id,
                        todayVn,
                        nowUtc,
                        lastTaskVerifiedDate,
                        season.BaselineLifecycle,
                        phiBasis);
                    if (applyResult.IsFailure && PhiScheduleRules.IsDenial(applyResult.Error))
                    {
                        applyResult = season.HoldAdjustmentForPhi(adjustment.Id, applyResult.Error);
                    }
                }
            }

            if (applyResult.IsFailure)
            {
                if (applyResult.Error == CropSeasonErrors.AdjustmentChainBlocked
                    || applyResult.Error == CropSeasonErrors.AdjustmentOrderViolation)
                {
                    return AdjustmentProcessOutcome.Skipped;
                }

                var safeDomainCode = SeasonalCarePlanEffectiveAdjustmentProcessor.MapDomainErrorToSafeFailureCode(applyResult.Error);
                await transaction.RollbackAsync(CancellationToken.None);
                await RecordAdjustmentFailureAsync(season.Id, adjustment.Id, safeDomainCode, nowUtc, CancellationToken.None);
                return AdjustmentProcessOutcome.Quarantined;
            }

            if (adjustment.Status == CarePlanAdjustmentStatus.Pending)
            {
                return AdjustmentProcessOutcome.Skipped;
            }

            var newValues = JsonSerializer.Serialize(new
            {
                adjustmentId = adjustment.Id,
                careActionId = adjustment.CareActionId,
                targetStageId = adjustment.TargetCropSeasonStageId,
                adjustedRule = adjustment.AdjustedRule,
                effectiveDate = adjustment.EffectiveDate,
                newCycleIntervalDays = adjustment.NewCycleIntervalDays,
                newOneTimeDate = adjustment.NewOneTimeDate,
                status = adjustment.Status.ToString(),
                complianceStatus = targetCare?.ComplianceStatus.ToString(),
                appliedExpectedDate = adjustment.AppliedExpectedDate,
                anchorVerifiedDate = adjustment.AnchorVerifiedDate
            });

            var changedFields = adjustment.Status == CarePlanAdjustmentStatus.Applied || targetCare?.ComplianceStatus != priorComplianceStatus
                ? "ExpectedCares,CarePlanAdjustments"
                : "CarePlanAdjustments";

            var historyReason = SeasonalCarePlanEffectiveAdjustmentProcessor.ResolveChangeHistoryReason(
                adjustment.Status,
                adjustment.ErrorMessage,
                adjustment.Reason);

            var history = ChangeHistory.Create(
                entityType: "CropSeason",
                entityId: season.Id,
                action: "Update",
                changedFields: changedFields,
                oldValues: oldValues,
                newValues: newValues,
                reason: historyReason,
                changedBy: null,
                actorType: ActorType.BackgroundJob,
                changedAt: nowUtc,
                clientIp: null);

            itemContext.Entry(season).Property(x => x.SeasonName).IsModified = true;
            await itemContext.ChangeHistories.AddAsync(history, cycleToken);

            await itemContext.SaveChangesAsync(cycleToken);
            await transaction.CommitAsync(cycleToken);
            return AdjustmentProcessOutcome.Processed;
        }
        catch (OperationCanceledException) when (cycleToken.IsCancellationRequested)
        {
            return AdjustmentProcessOutcome.YieldRequested;
        }
        catch (DbUpdateConcurrencyException)
        {
            logger.LogWarning(
                "Concurrency conflict while processing care plan adjustment {AdjustmentId} in crop season {CropSeasonId}; deferring remaining season adjustments",
                adjustmentId,
                seasonId);
            return AdjustmentProcessOutcome.ConcurrencyConflict;
        }
        catch (Exception ex)
        {
            var safeCode = SeasonalCarePlanEffectiveAdjustmentProcessor.MapExceptionToSafeFailureCode(ex);
            await RecordAdjustmentFailureAsync(seasonId, adjustmentId, safeCode, nowUtc, CancellationToken.None);
            return AdjustmentProcessOutcome.Quarantined;
        }
    }

    private async Task RecordAdjustmentFailureAsync(
        Guid cropSeasonId,
        Guid adjustmentId,
        string safeCode,
        DateTimeOffset nowUtc,
        CancellationToken ct)
    {
        try
        {
            await using var failureScope = scopeFactory.CreateAsyncScope();
            var failureContext = failureScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var nextAttemptAtUtc = nowUtc.Add(SeasonalCarePlanEffectiveAdjustmentProcessor.RetryBackoff).ToUniversalTime();
            var affectedRows = await failureContext.CarePlanAdjustments
                .Where(a => a.Id == adjustmentId && a.Status == CarePlanAdjustmentStatus.Pending)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(a => a.FailureCount, a => a.FailureCount + 1)
                        .SetProperty(
                            a => a.Status,
                            a => a.FailureCount + 1 >= CarePlanAdjustment.MaxFailureAttempts
                                ? CarePlanAdjustmentStatus.Failed
                                : CarePlanAdjustmentStatus.Pending)
                        .SetProperty(a => a.ErrorMessage, safeCode)
                        .SetProperty(a => a.NextAttemptAt, nextAttemptAtUtc),
                    ct);

            if (affectedRows > 0)
            {
                var currentStatus = await failureContext.CarePlanAdjustments
                    .AsNoTracking()
                    .Where(a => a.Id == adjustmentId)
                    .Select(a => a.Status)
                    .FirstOrDefaultAsync(ct);

                if (currentStatus == CarePlanAdjustmentStatus.Failed)
                {
                    logger.LogError(
                        "Care plan adjustment {AdjustmentId} in crop season {CropSeasonId} quarantined as Failed with safe code {FailureCode}",
                        adjustmentId,
                        cropSeasonId,
                        safeCode);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            logger.LogWarning(
                "Failed to persist quarantine state for adjustment {AdjustmentId} in crop season {CropSeasonId} with safe code {FailureCode}",
                adjustmentId,
                cropSeasonId,
                safeCode);
        }
    }

    private enum AdjustmentProcessOutcome
    {
        Processed,
        Skipped,
        Quarantined,
        ConcurrencyConflict,
        YieldRequested
    }

    private readonly record struct SeasonProcessResult(
        int ExecutedCount,
        bool HasMoreDueInSeason,
        bool ConcurrencyConflict,
        bool YieldRequested);
}
