using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.BackgroundJobs;

public sealed class RedisStageReviewReminderCoordinationLock(
    IServiceProvider serviceProvider,
    IOptions<RedisOptions> redisOptions,
    IOptions<ReminderJobsOptions> jobOptions,
    ILogger<RedisStageReviewReminderCoordinationLock> logger)
    : IStageReviewReminderCoordinationLock
{
    public const string LockKeySuffix = "lock:reminder:stage-review:processor";

    public ValueTask<CoordinationLockLease> TryAcquireAsync(CancellationToken cancellationToken)
    {
        return RedisReminderLockHelper.TryAcquireAsync(
            serviceProvider,
            redisOptions.Value.KeyPrefix,
            LockKeySuffix,
            jobOptions.Value.LockTtl,
            logger,
            cancellationToken);
    }
}
