using System.Data.Common;
using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Services;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Security;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace HQSCare.Infrastructure.BackgroundJobs;

internal interface ISeasonalCarePlanAdjustmentCoordinationLock
{
    Task<SeasonalCarePlanAdjustmentLockLease> TryAcquireAsync(TimeSpan ttl, CancellationToken ct);
}

internal interface ISeasonalCarePlanAdjustmentExecutionHook
{
    Task BeforeSaveAdjustmentAsync(Guid adjustmentId, Guid cropSeasonId, CancellationToken ct);
}

internal interface ISeasonalCarePlanAdjustmentCycleExecutor
{
    Task<Guid> ExecuteCycleAsync(Guid lastProcessedSeasonId, CancellationToken stoppingToken);
}

internal sealed class SeasonalCarePlanAdjustmentLockLease : IAsyncDisposable
{
    private Func<ValueTask>? _releaseAsync;

    private SeasonalCarePlanAdjustmentLockLease(bool shouldProceed, Func<ValueTask>? releaseAsync)
    {
        ShouldProceed = shouldProceed;
        _releaseAsync = releaseAsync;
    }

    public bool ShouldProceed { get; }

    internal static SeasonalCarePlanAdjustmentLockLease Acquired(Func<ValueTask> releaseAsync) =>
        new(true, releaseAsync);

    internal static SeasonalCarePlanAdjustmentLockLease FallbackProceed() =>
        new(true, null);

    internal static SeasonalCarePlanAdjustmentLockLease NotAcquired(Func<ValueTask>? releaseAsync = null) =>
        new(false, releaseAsync);

    public async ValueTask DisposeAsync()
    {
        var release = Interlocked.Exchange(ref _releaseAsync, null);
        if (release is null)
        {
            return;
        }

        try
        {
            await release();
        }
        catch (Exception)
        {
            // Lock TTL guarantees automatic expiry; never mask cycle outcome or shutdown on release failure.
        }
    }
}

internal sealed class RedisSeasonalCarePlanAdjustmentCoordinationLock(
    IServiceProvider serviceProvider,
    IOptions<RedisOptions> redisOptions,
    ILogger<RedisSeasonalCarePlanAdjustmentCoordinationLock> logger)
    : ISeasonalCarePlanAdjustmentCoordinationLock
{
    private const string _releaseLockLua = """
        if redis.call('GET', KEYS[1]) == ARGV[1] then
            return redis.call('DEL', KEYS[1])
        end
        return 0
        """;

    public async Task<SeasonalCarePlanAdjustmentLockLease> TryAcquireAsync(TimeSpan ttl, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        IConnectionMultiplexer? multiplexer;
        try
        {
            multiplexer = serviceProvider.GetService<IConnectionMultiplexer>();
        }
        catch (Exception)
        {
            logger.LogWarning("Redis coordination multiplexer failed to initialize for seasonal care plan adjustment processor; falling back to non-authoritative execution");
            return SeasonalCarePlanAdjustmentLockLease.FallbackProceed();
        }

        if (multiplexer is null)
        {
            logger.LogWarning("Redis coordination multiplexer is unavailable for seasonal care plan adjustment processor; falling back to non-authoritative execution");
            return SeasonalCarePlanAdjustmentLockLease.FallbackProceed();
        }

        var keyPrefix = redisOptions.Value.KeyPrefix?.Trim();
        var key = string.IsNullOrEmpty(keyPrefix)
            ? SeasonalCarePlanEffectiveAdjustmentProcessor.LockKeySuffix
            : $"{keyPrefix}:{SeasonalCarePlanEffectiveAdjustmentProcessor.LockKeySuffix}";
        var leaseToken = Guid.NewGuid().ToString("N");

        try
        {
            var db = multiplexer.GetDatabase();
            var acquired = await db.StringSetAsync(key, leaseToken, ttl, When.NotExists);
            if (!acquired)
            {
                return SeasonalCarePlanAdjustmentLockLease.NotAcquired();
            }

            return SeasonalCarePlanAdjustmentLockLease.Acquired(async () =>
            {
                try
                {
                    await db.ScriptEvaluateAsync(
                        _releaseLockLua,
                        [(RedisKey)key],
                        [(RedisValue)leaseToken]);
                }
                catch (Exception)
                {
                    logger.LogWarning("Failed to release Redis coordination lock for seasonal care plan adjustment processor");
                }
            });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            logger.LogWarning("Failed to acquire Redis coordination lock for seasonal care plan adjustment processor; falling back to non-authoritative execution");
            return SeasonalCarePlanAdjustmentLockLease.FallbackProceed();
        }
    }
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
                        && action is not null && PhiScheduleRules.RequiresReview(action))
                    {
                        var proposed = PhiScheduleRules.ProposedDate(
                            activeStage, targetCare, adjustment.NewCycleIntervalDays, adjustment.NewOneTimeDate, lastTaskVerifiedDate);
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

public sealed class SeasonalCarePlanEffectiveAdjustmentProcessor(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<SeasonalCarePlanEffectiveAdjustmentProcessor> logger)
    : BackgroundService
{
    private static readonly TimeZoneInfo _vietnamTimeZone = TimeZoneInfo.FindSystemTimeZoneById(VietnamTime.TimeZoneId);

    public static readonly TimeSpan CadenceInterval = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan LockTtl = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan MaxCycleRunTime = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan RetryBackoff = TimeSpan.FromMinutes(30);
    public const int BatchSize = 50;
    public const int MaxAdjustmentsPerCycle = 500;
    public const string LockKeySuffix = "lock:cropseason:careplan:processor";
    internal const string ClosedSeasonSupersedeReason = "Crop season is closed";
    internal const string OneTimeOutOfBoundsSupersedeReason = "OneTime date out of active season bounds";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (IsDocumentGenerationRun())
        {
            return;
        }

        var lastProcessedSeasonId = Guid.Empty;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var coordinationLock = scope.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCoordinationLock>();
                await using var lease = await coordinationLock.TryAcquireAsync(LockTtl, stoppingToken);

                if (lease.ShouldProceed)
                {
                    var executor = scope.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCycleExecutor>();
                    using var budgetCts = new CancellationTokenSource(MaxCycleRunTime, timeProvider);
                    using var cycleCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, budgetCts.Token);

                    try
                    {
                        lastProcessedSeasonId = await executor.ExecuteCycleAsync(lastProcessedSeasonId, cycleCts.Token);
                    }
                    catch (OperationCanceledException) when (budgetCts.IsCancellationRequested && !stoppingToken.IsCancellationRequested)
                    {
                        logger.LogInformation("Seasonal care plan adjustment cycle budget elapsed; yielding until next scheduled run");
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception)
            {
                logger.LogError("Seasonal care plan adjustment processing cycle failed");
            }

            if (stoppingToken.IsCancellationRequested)
            {
                return;
            }

            try
            {
                var delay = ComputeNextWakeDelay(timeProvider.GetUtcNow());
                await Task.Delay(delay, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
    }

    internal static TimeSpan ComputeNextWakeDelay(DateTimeOffset nowUtc)
    {
        var vnNow = TimeZoneInfo.ConvertTime(nowUtc, _vietnamTimeZone);
        var todayVn = DateOnly.FromDateTime(vnNow.DateTime);
        var nextMidnightBoundary = VietnamTime.GetStartOfVietnamDay(todayVn).AddSeconds(5);
        if (nextMidnightBoundary <= nowUtc)
        {
            nextMidnightBoundary = VietnamTime.GetStartOfVietnamDay(todayVn.AddDays(1)).AddSeconds(5);
        }

        var cadenceBoundary = nowUtc.Add(CadenceInterval);
        var nextWake = nextMidnightBoundary < cadenceBoundary ? nextMidnightBoundary : cadenceBoundary;
        var delay = nextWake - nowUtc;
        return delay > TimeSpan.Zero ? delay : TimeSpan.FromMilliseconds(1);
    }

    internal static bool IsOneTimeDateOutOfActiveSeasonBounds(
        DateOnly newOneTimeDate,
        DateOnly? activeStageStartDate,
        DateOnly? seasonEndDate)
    {
        if (activeStageStartDate.HasValue && newOneTimeDate < activeStageStartDate.Value)
        {
            return true;
        }

        if (seasonEndDate.HasValue && newOneTimeDate > seasonEndDate.Value)
        {
            return true;
        }

        return false;
    }

    internal static Guid ResolveNextPageCursor(
        IReadOnlyList<Guid> fetchedSeasonIds,
        int batchSize,
        Guid previousCursor,
        Guid? lastCompletedSeasonId,
        bool stoppedEarlyOrIncomplete)
    {
        if (stoppedEarlyOrIncomplete)
        {
            return lastCompletedSeasonId ?? previousCursor;
        }

        if (fetchedSeasonIds.Count < batchSize)
        {
            return Guid.Empty;
        }

        return fetchedSeasonIds[^1];
    }

    internal static string ResolveChangeHistoryReason(
        CarePlanAdjustmentStatus status,
        string? errorMessage,
        string adjustmentReason)
    {
        if (status == CarePlanAdjustmentStatus.Superseded && !string.IsNullOrWhiteSpace(errorMessage))
        {
            return errorMessage;
        }

        return adjustmentReason;
    }

    internal static DateOnly ToVietnamDate(DateTimeOffset utcTimestamp)
    {
        var local = TimeZoneInfo.ConvertTime(utcTimestamp, _vietnamTimeZone);
        return DateOnly.FromDateTime(local.DateTime);
    }

    internal static string MapExceptionToSafeFailureCode(Exception ex)
    {
        if (ex is TimeoutException or OperationCanceledException)
        {
            return CarePlanAdjustment.SafeFailureCodes.TransientTimeout;
        }

        if (ex is SqlException sqlEx && IsSqlTimeoutNumber(sqlEx.Number))
        {
            return CarePlanAdjustment.SafeFailureCodes.TransientTimeout;
        }

        if (ex.InnerException is SqlException innerSqlEx && IsSqlTimeoutNumber(innerSqlEx.Number))
        {
            return CarePlanAdjustment.SafeFailureCodes.TransientTimeout;
        }

        if (ex is (DbUpdateException or DbException) and not DbUpdateConcurrencyException)
        {
            return CarePlanAdjustment.SafeFailureCodes.TransientDatabaseError;
        }

        return CarePlanAdjustment.SafeFailureCodes.UnexpectedProcessingError;
    }

    internal static string MapDomainErrorToSafeFailureCode(Error error)
    {
        if (error == CropSeasonErrors.CareActionNotFound)
        {
            return CarePlanAdjustment.SafeFailureCodes.CareActionNotFound;
        }

        if (error == CropSeasonErrors.TargetStageMismatch
            || error == CropSeasonErrors.StageNotFound
            || error == CropSeasonErrors.LifecycleStageNotFound
            || string.Equals(error.Code, "CropSeason.SeasonalStageNotFound", StringComparison.Ordinal))
        {
            return CarePlanAdjustment.SafeFailureCodes.TargetStageMismatch;
        }

        return CarePlanAdjustment.SafeFailureCodes.InvalidAdjustmentState;
    }

    private static bool IsSqlTimeoutNumber(int number) =>
        number is -2 or 121 or 258;

    private static bool IsDocumentGenerationRun()
        => AppDomain.CurrentDomain.FriendlyName.Contains("getdocument", StringComparison.OrdinalIgnoreCase)
            || Environment.GetCommandLineArgs().Any(arg => arg.Contains("getdocument", StringComparison.OrdinalIgnoreCase));
}
