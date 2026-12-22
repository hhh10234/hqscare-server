using HQSCare.Application.Common.Time;
using HQSCare.Infrastructure.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.BackgroundJobs;

// JOB-06 (GBR-144): daily at 07:00 Vietnam time, deadline reminders for the output-contract flow.
public sealed class SupplyDeadlineReminderJob(
    IServiceScopeFactory scopeFactory,
    ISupplyDeadlineReminderCoordinationLock coordinationLock,
    TimeProvider timeProvider,
    IOptions<ReminderJobsOptions> options,
    ILogger<SupplyDeadlineReminderJob> logger,
    Func<bool>? isDocumentGenerationRun = null)
    : BackgroundService
{
    public static readonly TimeOnly DispatchTimeVietnam = new(7, 0);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (CareDueReminderJob.IsDocumentGenerationRun(isDocumentGenerationRun))
        {
            return;
        }
        while (!stoppingToken.IsCancellationRequested)
        {
            var failed = false;
            try
            {
                var now = timeProvider.GetUtcNow();
                var today = now.ToVietnamDate();
                if (now - VietnamTime.GetStartOfVietnamDay(today) >= DispatchTimeVietnam.ToTimeSpan())
                {
                    await using var lease = await coordinationLock.TryAcquireAsync(stoppingToken);
                    if (lease.ShouldProceed)
                    {
                        await using var scope = scopeFactory.CreateAsyncScope();
                        var executor = scope.ServiceProvider.GetRequiredService<SupplyDeadlineReminderCycleExecutor>();
                        await executor.RunAsync(today, now, stoppingToken);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                failed = true;
                logger.LogError("SupplyDeadlineReminderJob cycle failed. ErrorCode={ErrorCode}", ReminderErrorClassifier.MapToSafeErrorCode(ex));
            }
            var delay = failed ? options.Value.RetryBackoff : ReminderScheduleHelper.ComputeNextWakeDelay(timeProvider.GetUtcNow(), DispatchTimeVietnam);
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
