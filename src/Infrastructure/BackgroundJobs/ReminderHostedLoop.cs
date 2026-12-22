using HQSCare.Infrastructure.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.BackgroundJobs;

internal static class ReminderHostedLoop
{
    internal static async Task RunAsync(
        IServiceScopeFactory scopeFactory,
        Func<CancellationToken, ValueTask<CoordinationLockLease>> tryAcquireAsync,
        Func<IServiceProvider, Guid, CancellationToken, Task<ReminderCycleResult>> executeCycleAsync,
        TimeProvider timeProvider,
        IOptions<ReminderJobsOptions> options,
        Func<bool>? isDocumentGenerationRun,
        Action<string> logCycleFailure,
        CancellationToken stoppingToken)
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
                await using var lease = await tryAcquireAsync(stoppingToken);
                if (lease.ShouldProceed)
                {
                    await using var scope = scopeFactory.CreateAsyncScope();
                    var result = await executeCycleAsync(scope.ServiceProvider, cursor, stoppingToken);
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
                logCycleFailure(ReminderErrorClassifier.MapToSafeErrorCode(ex));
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
