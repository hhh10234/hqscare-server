using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.BackgroundJobs;

public sealed class CareDueReminderCycleExecutor(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptions<ReminderJobsOptions> options,
    ILogger<CareDueReminderCycleExecutor> logger)
    : ICareDueReminderCycleExecutor
{
    private const string _jobName = "CareDueReminderJob";

    public async Task<ReminderCycleResult> ExecuteCycleAsync(
        Guid lastProcessedId,
        CancellationToken stoppingToken)
    {
        var jobOptions = options.Value;
        var startedTimestamp = timeProvider.GetTimestamp();
        var utcNow = timeProvider.GetUtcNow();
        var effectiveRunDate = ReminderScheduleHelper.ResolveEffectiveRunDate(utcNow);
        var (windowStart, windowEnd) = ReminderScheduleHelper.GetCareDueWindow(effectiveRunDate, jobOptions.MaxCatchUpDays);

        using var budgetCts = new CancellationTokenSource(jobOptions.MaxCycleRunTime, timeProvider);
        using var cycleCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, budgetCts.Token);

        var cursor = lastProcessedId;
        Guid? lastCompletedId = null;
        var evaluatedCount = 0;
        var createdCount = 0;
        var deduplicatedCount = 0;
        var suppressedCount = 0;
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

                IReadOnlyList<CareDueReminderCandidate> batch;
                await using (var readScope = scopeFactory.CreateAsyncScope())
                {
                    var readStore = readScope.ServiceProvider.GetRequiredService<ICareDueReminderStore>();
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

                    if (!IsEligible(candidate, windowStart, windowEnd))
                    {
                        skippedCount++;
                        lastCompletedId = candidate.ExpectedCareId;
                        continue;
                    }

                    if (ShouldSuppress(candidate))
                    {
                        suppressedCount++;
                        lastCompletedId = candidate.ExpectedCareId;
                        continue;
                    }

                    var deduplicationKey = ReminderNotificationFormatter.BuildCareDueDeduplicationKey(
                        candidate.ExpectedCareId,
                        candidate.ExpectedDate);

                    try
                    {
                        await using var itemScope = scopeFactory.CreateAsyncScope();
                        var itemStore = itemScope.ServiceProvider.GetRequiredService<ICareDueReminderStore>();

                        if (await itemStore.ExistsByDeduplicationKeyAsync(deduplicationKey, cycleCts.Token))
                        {
                            deduplicatedCount++;
                            lastCompletedId = candidate.ExpectedCareId;
                            continue;
                        }

                        var content = ReminderNotificationFormatter.FormatCareDueContent(
                            candidate.CareType,
                            candidate.SeasonName,
                            candidate.ZoneName,
                            candidate.ExpectedDate);

                        var notification = Notification.Create(
                            candidate.OwnerId!.Value,
                            ReminderNotificationFormatter.CareDueEventType,
                            content,
                            utcNow,
                            RecordTypeWhitelist.ExpectedCare,
                            candidate.ExpectedCareId,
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
                        lastCompletedId = candidate.ExpectedCareId;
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
                        lastCompletedId = candidate.ExpectedCareId;

                        logger.LogWarning(
                            "Failed to dispatch notification in {JobName}. ExpectedCareId={ExpectedCareId} ErrorCode={ErrorCode}",
                            _jobName,
                            candidate.ExpectedCareId,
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

                cursor = batch[^1].ExpectedCareId;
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
                suppressedCount,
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
            suppressedCount,
            skippedCount,
            failedCount);
    }

    private static bool IsEligible(
        CareDueReminderCandidate candidate,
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
            && ReminderScheduleHelper.IsDueOrWithinCatchUp(candidate.ExpectedDate, windowStart, windowEnd);
    }

    private static bool ShouldSuppress(CareDueReminderCandidate candidate)
    {
        var linkedTasks = candidate.LinkedTasks
            .Where(t => t.ExpectedCareId == candidate.ExpectedCareId)
            .ToList();

        if (linkedTasks.Any(t => t.Status is CareTaskStatus.Scheduled or CareTaskStatus.InProgress or CareTaskStatus.Completed))
        {
            return true;
        }

        if (candidate.Recurrence != CareActionRecurrence.OneTime)
        {
            return false;
        }

        var verifiedTasks = linkedTasks
            .Where(t => t.Status == CareTaskStatus.Verified)
            .ToList();

        if (verifiedTasks.Count == 0)
        {
            return false;
        }

        var latestVerifiedAt = verifiedTasks.Max(t => t.VerifiedAt);
        if (!latestVerifiedAt.HasValue)
        {
            return true;
        }

        var hasNewerAppliedOneTimeAdjustment = candidate.Adjustments.Any(a =>
            a.IsApplied
            && a.TargetCropSeasonStageId == candidate.CropSeasonStageId
            && a.CareActionId == candidate.CareActionId
            && a.NewOneTimeDate.HasValue
            && a.AppliedAt.HasValue
            && a.AppliedAt.Value > latestVerifiedAt.Value);

        return !hasNewerAppliedOneTimeAdjustment;
    }
}

internal static class ReminderErrorClassifier
{
    public static string MapToSafeErrorCode(Exception ex)
    {
        if (ex is TimeoutException or OperationCanceledException)
        {
            return "TransientTimeout";
        }

        if (ex is Microsoft.Data.SqlClient.SqlException sqlEx && IsSqlTimeoutNumber(sqlEx.Number))
        {
            return "TransientTimeout";
        }

        if (ex.InnerException is Microsoft.Data.SqlClient.SqlException innerSqlEx && IsSqlTimeoutNumber(innerSqlEx.Number))
        {
            return "TransientTimeout";
        }

        if (ex is Microsoft.EntityFrameworkCore.DbUpdateException or System.Data.Common.DbException)
        {
            return "TransientDatabaseError";
        }

        return "UnexpectedProcessingError";
    }

    private static bool IsSqlTimeoutNumber(int number) => number is -2 or 121 or 258;
}
