using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.BackgroundJobs;

public interface ISupplyDeadlineReminderCoordinationLock
{
    ValueTask<CoordinationLockLease> TryAcquireAsync(CancellationToken cancellationToken);
}

public sealed class RedisSupplyDeadlineReminderCoordinationLock(
    IServiceProvider serviceProvider,
    IOptions<RedisOptions> redisOptions,
    IOptions<ReminderJobsOptions> jobOptions,
    ILogger<RedisSupplyDeadlineReminderCoordinationLock> logger)
    : ISupplyDeadlineReminderCoordinationLock
{
    public const string LockKeySuffix = "lock:reminder:supply-deadlines:processor";

    public ValueTask<CoordinationLockLease> TryAcquireAsync(CancellationToken cancellationToken) =>
        RedisReminderLockHelper.TryAcquireAsync(serviceProvider, redisOptions.Value.KeyPrefix, LockKeySuffix, jobOptions.Value.LockTtl, logger,
            cancellationToken);
}
