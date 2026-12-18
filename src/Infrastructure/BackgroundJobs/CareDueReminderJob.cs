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

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        ReminderHostedLoop.RunAsync(
            scopeFactory,
            coordinationLock.TryAcquireAsync,
            static (services, cursor, cancellationToken) => services.GetRequiredService<ICareDueReminderCycleExecutor>()
                .ExecuteCycleAsync(cursor, cancellationToken),
            timeProvider,
            options,
            isDocumentGenerationRun,
            errorCode => logger.LogError("CareDueReminderJob cycle failed. ErrorCode={ErrorCode}", errorCode),
            stoppingToken);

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
