using HQSCare.Infrastructure.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.BackgroundJobs;

public sealed class CareDueReminderJob(
    IServiceScopeFactory scopeFactory,
    ICareDueReminderCoordinationLock coordinationLock,
    TimeProvider timeProvider,
    IOptions<ReminderJobsOptions> options,
    ILogger<CareDueReminderJob> logger,
    Func<bool>? isDocumentGenerationRun = null)
    : BackgroundService
{
    public const string LockKeySuffix = RedisCareDueReminderCoordinationLock.LockKeySuffix;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (IsDocumentGenerationRun(isDocumentGenerationRun))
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
                    var executor = scope.ServiceProvider.GetRequiredService<ICareDueReminderCycleExecutor>();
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
                    "CareDueReminderJob cycle failed. ErrorCode={ErrorCode}",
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

    internal static bool IsDocumentGenerationRun(Func<bool>? overrideCheck)
    {
        if (overrideCheck is not null)
        {
            return overrideCheck();
        }

        return AppDomain.CurrentDomain.FriendlyName.Contains("getdocument", StringComparison.OrdinalIgnoreCase)
            || Environment.GetCommandLineArgs().Any(arg => arg.Contains("getdocument", StringComparison.OrdinalIgnoreCase));
    }
}
