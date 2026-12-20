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

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        ReminderHostedLoop.RunAsync(
            scopeFactory,
            coordinationLock.TryAcquireAsync,
            static (services, cursor, cancellationToken) => services.GetRequiredService<IStageReviewReminderCycleExecutor>()
                .ExecuteCycleAsync(cursor, cancellationToken),
            timeProvider,
            options,
            isDocumentGenerationRun,
            errorCode => logger.LogError("StageReviewReminderJob cycle failed. ErrorCode={ErrorCode}", errorCode),
            stoppingToken);
}
