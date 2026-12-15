using HQSCare.Infrastructure.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace HQSCare.Infrastructure.BackgroundJobs;

internal interface ISeasonalCarePlanAdjustmentCoordinationLock
{
    Task<SeasonalCarePlanAdjustmentLockLease> TryAcquireAsync(TimeSpan ttl, CancellationToken ct);
}

internal sealed class SeasonalCarePlanAdjustmentLockLease : IAsyncDisposable
{
    private Func<ValueTask>? _releaseAsync;

    private SeasonalCarePlanAdjustmentLockLease(bool shouldProceed, Func<ValueTask>? releaseAsync)
    {
        ShouldProceed = shouldProceed;
        _releaseAsync = releaseAsync;
    }

    public bool ShouldProceed { get; }

    internal static SeasonalCarePlanAdjustmentLockLease Acquired(Func<ValueTask> releaseAsync) =>
        new(true, releaseAsync);

    internal static SeasonalCarePlanAdjustmentLockLease FallbackProceed() =>
        new(true, null);

    internal static SeasonalCarePlanAdjustmentLockLease NotAcquired(Func<ValueTask>? releaseAsync = null) =>
        new(false, releaseAsync);

    public async ValueTask DisposeAsync()
    {
        var release = Interlocked.Exchange(ref _releaseAsync, null);
        if (release is null)
        {
            return;
        }

        try
        {
            await release();
        }
        catch (Exception)
        {
            // Lock TTL guarantees automatic expiry; never mask cycle outcome or shutdown on release failure.
        }
    }
}

internal sealed class RedisSeasonalCarePlanAdjustmentCoordinationLock(
    IServiceProvider serviceProvider,
    IOptions<RedisOptions> redisOptions,
    ILogger<RedisSeasonalCarePlanAdjustmentCoordinationLock> logger)
    : ISeasonalCarePlanAdjustmentCoordinationLock
{
    private const string _releaseLockLua = """
        if redis.call('GET', KEYS[1]) == ARGV[1] then
            return redis.call('DEL', KEYS[1])
        end
        return 0
        """;

    public async Task<SeasonalCarePlanAdjustmentLockLease> TryAcquireAsync(TimeSpan ttl, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        IConnectionMultiplexer? multiplexer;
        try
        {
            multiplexer = serviceProvider.GetService<IConnectionMultiplexer>();
        }
        catch (Exception)
        {
            logger.LogWarning("Redis coordination multiplexer failed to initialize for seasonal care plan adjustment processor; falling back to non-authoritative execution");
            return SeasonalCarePlanAdjustmentLockLease.FallbackProceed();
        }

        if (multiplexer is null)
        {
            logger.LogWarning("Redis coordination multiplexer is unavailable for seasonal care plan adjustment processor; falling back to non-authoritative execution");
            return SeasonalCarePlanAdjustmentLockLease.FallbackProceed();
        }

        var keyPrefix = redisOptions.Value.KeyPrefix?.Trim();
        var key = string.IsNullOrEmpty(keyPrefix)
            ? SeasonalCarePlanEffectiveAdjustmentProcessor.LockKeySuffix
            : $"{keyPrefix}:{SeasonalCarePlanEffectiveAdjustmentProcessor.LockKeySuffix}";
        var leaseToken = Guid.NewGuid().ToString("N");

        try
        {
            var db = multiplexer.GetDatabase();
            var acquired = await db.StringSetAsync(key, leaseToken, ttl, When.NotExists);
            if (!acquired)
            {
                return SeasonalCarePlanAdjustmentLockLease.NotAcquired();
            }

            return SeasonalCarePlanAdjustmentLockLease.Acquired(async () =>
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
                    logger.LogWarning("Failed to release Redis coordination lock for seasonal care plan adjustment processor");
                }
            });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            logger.LogWarning("Failed to acquire Redis coordination lock for seasonal care plan adjustment processor; falling back to non-authoritative execution");
            return SeasonalCarePlanAdjustmentLockLease.FallbackProceed();
        }
    }
}
