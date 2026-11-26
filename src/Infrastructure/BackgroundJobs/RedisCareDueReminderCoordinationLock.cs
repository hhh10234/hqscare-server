using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace HQSCare.Infrastructure.BackgroundJobs;

public sealed class RedisCareDueReminderCoordinationLock(
    IServiceProvider serviceProvider,
    IOptions<RedisOptions> redisOptions,
    IOptions<ReminderJobsOptions> jobOptions,
    ILogger<RedisCareDueReminderCoordinationLock> logger)
    : ICareDueReminderCoordinationLock
{
    public const string LockKeySuffix = "lock:reminder:care-due:processor";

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

internal static class RedisReminderLockHelper
{
    private const string _releaseLockLua = """
        if redis.call('GET', KEYS[1]) == ARGV[1] then
            return redis.call('DEL', KEYS[1])
        end
        return 0
        """;

    public static async ValueTask<CoordinationLockLease> TryAcquireAsync(
        IServiceProvider serviceProvider,
        string? rawKeyPrefix,
        string lockKeySuffix,
        TimeSpan lockTtl,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        IConnectionMultiplexer? multiplexer;
        try
        {
            multiplexer = serviceProvider.GetService<IConnectionMultiplexer>();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            logger.LogWarning(
                "Redis coordination multiplexer failed to initialize for {LockSuffix}; falling back cleanly. ErrorCode={ErrorCode}",
                lockKeySuffix,
                "RedisCoordinationFallback");
            return CoordinationLockLease.FallbackProceed();
        }

        if (multiplexer is null)
        {
            logger.LogWarning(
                "Redis coordination multiplexer unavailable for {LockSuffix}; falling back cleanly. ErrorCode={ErrorCode}",
                lockKeySuffix,
                "RedisCoordinationFallback");
            return CoordinationLockLease.FallbackProceed();
        }

        var trimmedPrefix = rawKeyPrefix?.Trim().TrimEnd(':');
        var key = string.IsNullOrEmpty(trimmedPrefix)
            ? lockKeySuffix
            : $"{trimmedPrefix}:{lockKeySuffix}";
        var leaseToken = Guid.NewGuid().ToString("N");

        try
        {
            var db = multiplexer.GetDatabase();
            var acquired = await db.StringSetAsync(key, leaseToken, lockTtl, When.NotExists);
            if (!acquired)
            {
                return CoordinationLockLease.NotAcquired();
            }

            return CoordinationLockLease.Acquired(async () =>
            {
                try
                {
                    await db.ScriptEvaluateAsync(
                        _releaseLockLua,
                        [(RedisKey)key],
                        [(RedisValue)leaseToken]);
                }
                catch (Exception)
                {
                    logger.LogWarning(
                        "Failed to release Redis coordination lock for {LockSuffix}; relying on lock TTL. ErrorCode={ErrorCode}",
                        lockKeySuffix,
                        "RedisLockReleaseFailed");
                }
            });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            logger.LogWarning(
                "Failed to acquire Redis coordination lock for {LockSuffix}; falling back cleanly. ErrorCode={ErrorCode}",
                lockKeySuffix,
                "RedisCoordinationFallback");
            return CoordinationLockLease.FallbackProceed();
        }
    }
}
