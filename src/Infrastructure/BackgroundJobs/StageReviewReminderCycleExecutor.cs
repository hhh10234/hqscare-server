using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.BackgroundJobs;

public sealed class StageReviewReminderCycleExecutor(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptions<ReminderJobsOptions> options,
    ILogger<StageReviewReminderCycleExecutor> logger)
    : IStageReviewReminderCycleExecutor
{
    private const string _jobName = "StageReviewReminderJob";

    public async Task<ReminderCycleResult> ExecuteCycleAsync(
        Guid lastProcessedId,
        CancellationToken stoppingToken)
    {
        var jobOptions = options.Value;
        var startedTimestamp = timeProvider.GetTimestamp();
        var utcNow = timeProvider.GetUtcNow();
        var effectiveRunDate = ReminderScheduleHelper.ResolveEffectiveRunDate(utcNow);
        var (windowStart, windowEnd) = ReminderScheduleHelper.GetStageReviewWindow(effectiveRunDate, jobOptions.MaxCatchUpDays);

        using var budgetCts = new CancellationTokenSource(jobOptions.MaxCycleRunTime, timeProvider);
        using var cycleCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, budgetCts.Token);

        var cursor = lastProcessedId;
        Guid? lastCompletedId = null;
        var evaluatedCount = 0;
        var createdCount = 0;
        var deduplicatedCount = 0;
        var skippedCount = 0;
        var failedCount = 0;
        var dispatchAttempts = 0;
        var continuationPending = false;

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                if (budgetCts.IsCancellationRequested)
                {
                    continuationPending = true;
                    cursor = lastCompletedId ?? cursor;
                    break;
                }

                IReadOnlyList<StageReviewReminderCandidate> batch;
                await using (var readScope = scopeFactory.CreateAsyncScope())
                {
                    var readStore = readScope.ServiceProvider.GetRequiredService<IStageReviewReminderStore>();
                    batch = await readStore.GetCandidateBatchAsync(cursor, jobOptions.BatchSize, cycleCts.Token);
                }

                if (batch.Count == 0)
                {
                    cursor = Guid.Empty;
                    continuationPending = false;
                    break;
                }

                var yieldedInBatch = false;
                for (var i = 0; i < batch.Count; i++)
                {
                    if (stoppingToken.IsCancellationRequested || budgetCts.IsCancellationRequested)
                    {
                        continuationPending = true;
                        cursor = lastCompletedId ?? cursor;
                        yieldedInBatch = true;
                        break;
                    }

                    if (dispatchAttempts >= jobOptions.MaxNotificationsPerCycle)
                    {
                        continuationPending = true;
                        cursor = lastCompletedId ?? cursor;
                        yieldedInBatch = true;
                        break;
                    }

                    var candidate = batch[i];
                    evaluatedCount++;

                    var effectiveReviewDate = ResolveEffectiveReviewDate(candidate);
                    if (!IsEligible(candidate, effectiveReviewDate, windowStart, windowEnd))
                    {
                        skippedCount++;
                        lastCompletedId = candidate.CropSeasonStageId;
                        continue;
                    }

                    var deduplicationKey = ReminderNotificationFormatter.BuildStageReviewDeduplicationKey(
                        candidate.CropSeasonStageId,
                        effectiveReviewDate);

                    try
                    {
                        await using var itemScope = scopeFactory.CreateAsyncScope();
                        var itemStore = itemScope.ServiceProvider.GetRequiredService<IStageReviewReminderStore>();

                        if (await itemStore.ExistsByDeduplicationKeyAsync(deduplicationKey, cycleCts.Token))
                        {
                            deduplicatedCount++;
                            lastCompletedId = candidate.CropSeasonStageId;
                            continue;
                        }

                        var content = ReminderNotificationFormatter.FormatStageReviewContent(
                            candidate.StageName,
                            candidate.SeasonName,
                            candidate.ZoneName,
                            effectiveReviewDate);

                        var notification = Notification.Create(
                            candidate.OwnerId!.Value,
                            ReminderNotificationFormatter.StageReviewEventType,
                            content,
                            utcNow,
                            RecordTypeWhitelist.CropSeason,
                            candidate.CropSeasonId,
                            deduplicationKey);

                        var outcome = await itemStore.SaveNotificationAsync(notification, stoppingToken);
                        if (outcome == NotificationPersistenceOutcome.Created)
                        {
                            createdCount++;
                        }
                        else
                        {
                            deduplicatedCount++;
                        }

                        dispatchAttempts++;
                        lastCompletedId = candidate.CropSeasonStageId;
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        continuationPending = true;
                        cursor = lastCompletedId ?? cursor;
                        yieldedInBatch = true;
                        break;
                    }
                    catch (OperationCanceledException) when (budgetCts.IsCancellationRequested)
                    {
                        continuationPending = true;
                        cursor = lastCompletedId ?? cursor;
                        yieldedInBatch = true;
                        break;
                    }
                    catch (Exception ex)
                    {
                        failedCount++;
                        dispatchAttempts++;
                        lastCompletedId = candidate.CropSeasonStageId;

                        logger.LogWarning(
                            "Failed to dispatch notification in {JobName}. CropSeasonStageId={CropSeasonStageId} CropSeasonId={CropSeasonId} ErrorCode={ErrorCode}",
                            _jobName,
                            candidate.CropSeasonStageId,
                            candidate.CropSeasonId,
                            ReminderErrorClassifier.MapToSafeErrorCode(ex));
                    }
                }

                if (yieldedInBatch)
                {
                    break;
                }

                if (dispatchAttempts >= jobOptions.MaxNotificationsPerCycle && batch.Count >= jobOptions.BatchSize)
                {
                    continuationPending = true;
                    cursor = lastCompletedId ?? cursor;
                    break;
                }

                if (batch.Count < jobOptions.BatchSize)
                {
                    cursor = Guid.Empty;
                    continuationPending = false;
                    break;
                }

                cursor = batch[^1].CropSeasonStageId;
                lastCompletedId = cursor;
            }
        }
        catch (OperationCanceledException) when (budgetCts.IsCancellationRequested && !stoppingToken.IsCancellationRequested)
        {
            continuationPending = true;
            cursor = lastCompletedId ?? cursor;
            if (logger.IsEnabled(LogLevel.Information))
            {
                logger.LogInformation(
                    "Cycle budget elapsed for {JobName}; yielding cleanly at cursor {CursorId}",
                    _jobName,
                    cursor);
            }
        }

        var elapsedMs = timeProvider.GetElapsedTime(startedTimestamp).TotalMilliseconds;
        if (logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Completed cycle for {JobName}. EffectiveRunDate={EffectiveRunDate} EvaluatedCount={EvaluatedCount} CreatedCount={CreatedCount} DeduplicatedCount={DeduplicatedCount} SuppressedCount={SuppressedCount} SkippedCount={SkippedCount} FailedCount={FailedCount} ElapsedMs={ElapsedMs}",
                _jobName,
                effectiveRunDate,
                evaluatedCount,
                createdCount,
                deduplicatedCount,
                0,
                skippedCount,
                failedCount,
                elapsedMs);
        }

        return new ReminderCycleResult(
            cursor,
            continuationPending,
            evaluatedCount,
            createdCount,
            deduplicatedCount,
            SuppressedCount: 0,
            skippedCount,
            failedCount);
    }

    private static DateOnly ResolveEffectiveReviewDate(StageReviewReminderCandidate candidate)
    {
        var latestKeepNextReviewDate = candidate.Reviews
            .Where(r => r.Decision == StageReviewDecision.Keep && r.NextReviewDate.HasValue)
            .OrderByDescending(r => r.ReviewDate)
            .ThenByDescending(r => r.NextReviewDate)
            .ThenByDescending(r => r.ReviewId)
            .Select(r => r.NextReviewDate)
            .FirstOrDefault();

        return latestKeepNextReviewDate ?? candidate.ExpectedReviewDate;
    }

    private static bool IsEligible(
        StageReviewReminderCandidate candidate,
        DateOnly effectiveReviewDate,
        DateOnly windowStart,
        DateOnly windowEnd)
    {
        return candidate.OrchardStatus == OrchardStatus.Active
            && candidate.OwnerId.HasValue
            && candidate.OwnerId.Value != Guid.Empty
            && candidate.OwnerIsActive
            && !candidate.OwnerIsDeleted
            && candidate.SeasonStatus == CropSeasonStatus.Active
            && candidate.StageStatus == CropSeasonStageStatus.Active
            && ReminderScheduleHelper.IsDueOrWithinCatchUp(effectiveReviewDate, windowStart, windowEnd);
    }
}
