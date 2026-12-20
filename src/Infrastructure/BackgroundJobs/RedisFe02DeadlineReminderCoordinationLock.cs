using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.BackgroundJobs;

public interface IFe02DeadlineReminderCoordinationLock
{
    ValueTask<CoordinationLockLease> TryAcquireAsync(CancellationToken cancellationToken);
}

public sealed class RedisFe02DeadlineReminderCoordinationLock(
    IServiceProvider serviceProvider,
    IOptions<RedisOptions> redisOptions,
    IOptions<ReminderJobsOptions> jobOptions,
    ILogger<RedisFe02DeadlineReminderCoordinationLock> logger)
    : IFe02DeadlineReminderCoordinationLock
{
    public const string LockKeySuffix = "lock:reminder:fe02-deadlines:processor";

    public ValueTask<CoordinationLockLease> TryAcquireAsync(CancellationToken cancellationToken) =>
        RedisReminderLockHelper.TryAcquireAsync(serviceProvider, redisOptions.Value.KeyPrefix, LockKeySuffix, jobOptions.Value.LockTtl, logger,
            cancellationToken);
}
