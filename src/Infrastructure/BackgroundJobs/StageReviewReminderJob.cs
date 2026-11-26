using HQSCare.Infrastructure.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.BackgroundJobs;

public sealed class StageReviewReminderJob(
    IServiceScopeFactory scopeFactory,
    IStageReviewReminderCoordinationLock coordinationLock,
    TimeProvider timeProvider,
    IOptions<ReminderJobsOptions> options,
    ILogger<StageReviewReminderJob> logger,
    Func<bool>? isDocumentGenerationRun = null)
    : BackgroundService
{
    public const string LockKeySuffix = RedisStageReviewReminderCoordinationLock.LockKeySuffix;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (CareDueReminderJob.IsDocumentGenerationRun(isDocumentGenerationRun))
        {
            return;
        }

        var cursor = Guid.Empty;
        while (!stoppingToken.IsCancellationRequested)
        {
            var continuationPending = false;
            var cycleFailed = false;

            try
            {
                await using var lease = await coordinationLock.TryAcquireAsync(stoppingToken);
                if (lease.ShouldProceed)
                {
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var executor = scope.ServiceProvider.GetRequiredService<IStageReviewReminderCycleExecutor>();
                    var result = await executor.ExecuteCycleAsync(cursor, stoppingToken);
                    cursor = result.NextCursorId;
                    continuationPending = result.ContinuationPending;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                cycleFailed = true;
                logger.LogError(
                    "StageReviewReminderJob cycle failed. ErrorCode={ErrorCode}",
                    ReminderErrorClassifier.MapToSafeErrorCode(ex));
            }

            if (stoppingToken.IsCancellationRequested)
            {
                return;
            }

            var jobOptions = options.Value;
            var delay = cycleFailed
                ? jobOptions.RetryBackoff
                : ReminderScheduleHelper.ComputeNextWakeDelay(
                    timeProvider.GetUtcNow(),
                    continuationPending,
                    jobOptions.ContinuationDelay);

            try
            {
                await Task.Delay(delay, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
    }
}
