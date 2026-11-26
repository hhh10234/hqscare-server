using System.Globalization;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace HQSCare.Infrastructure.Security;

/// <summary>
/// Fail-closed Redis C2 fixed-window (60s) rate limiter for anonymous Worker Portal and Owner rejoin endpoints.
/// Uses <see cref="TimeProvider"/> aligned 60-second buckets so FakeTimeProvider window advances are deterministic.
/// </summary>
internal sealed class RedisWorkerPortalRateLimiter(
    IConnectionMultiplexer redis,
    IOptions<RedisOptions> redisOptions,
    TimeProvider timeProvider,
    ILogger<RedisWorkerPortalRateLimiter> logger) : IWorkerPortalRateLimiter
{
    private const int WindowSeconds = 60;
    private const int KeyExpirySeconds = 120;

    private const string FixedWindowMultiBucketScript = """
        for i = 1, #KEYS do
            local current = tonumber(redis.call('GET', KEYS[i]) or '0')
            if current >= tonumber(ARGV[i]) then
                return 0
            end
        end
        for i = 1, #KEYS do
            local nextVal = redis.call('INCR', KEYS[i])
            if nextVal == 1 then
                redis.call('EXPIRE', KEYS[i], tonumber(ARGV[#KEYS + 1]))
            end
        end
        return 1
        """;

    public Task<Result> CheckAndConsumeCoarseIngressAsync(string clientIp, CancellationToken ct = default)
        => ConsumeFixedWindowAsync(
            [
                (BuildKey("coarse", "ip", SanitizeSegment(clientIp)), 1200),
                (BuildKey("coarse", "shared"), 3000),
            ],
            ct);

    public Task<Result> CheckAndConsumeBootstrapAsync(
        string clientIp,
        string tokenDigest,
        CancellationToken ct = default)
        => ConsumeFixedWindowAsync(
            [
                (BuildKey("bootstrap", "digest", SanitizeSegment(tokenDigest)), 20),
                (BuildKey("bootstrap", "ip", SanitizeSegment(clientIp)), 60),
                (BuildKey("bootstrap", "shared"), 200),
            ],
            ct);

    public Task<Result> CheckAndConsumeJoinOrRejoinAsync(
        string clientIp,
        Guid bootstrapSid,
        Guid taskId,
        CancellationToken ct = default)
        => ConsumeFixedWindowAsync(
            [
                (BuildKey("join", "sid", bootstrapSid.ToString("N")), 15),
                (BuildKey("join", "ip", SanitizeSegment(clientIp)), 60),
                (BuildKey("join", "task", taskId.ToString("N")), 60),
            ],
            ct);

    public Task<Result> CheckAndConsumeRecoveryPollAsync(
        Guid recoverySid,
        Guid taskId,
        CancellationToken ct = default)
        => ConsumeFixedWindowAsync(
            [
                (BuildKey("poll", "sid", recoverySid.ToString("N")), 30),
                (BuildKey("poll", "task", taskId.ToString("N")), 120),
            ],
            ct);

    public Task<Result> CheckAndConsumeRecoveryRedeemAsync(
        Guid recoverySid,
        Guid taskId,
        CancellationToken ct = default)
        => ConsumeFixedWindowAsync(
            [
                (BuildKey("redeem", "sid", recoverySid.ToString("N")), 10),
                (BuildKey("redeem", "task", taskId.ToString("N")), 30),
            ],
            ct);

    public Task<Result> CheckAndConsumeOwnerQueueAsync(
        Guid ownerUserId,
        Guid taskId,
        CancellationToken ct = default)
        => ConsumeFixedWindowAsync(
            [
                (BuildKey("owner-queue", "user", ownerUserId.ToString("N")), 60),
                (BuildKey("owner-queue", "task", taskId.ToString("N")), 120),
            ],
            ct);

    public Task<Result> CheckAndConsumeOwnerRejoinMutationAsync(
        Guid ownerUserId,
        Guid taskId,
        CancellationToken ct = default)
        => ConsumeFixedWindowAsync(
            [
                (BuildKey("owner-mut", "user", ownerUserId.ToString("N")), 30),
                (BuildKey("owner-mut", "task", taskId.ToString("N")), 60),
            ],
            ct);

    public Task<Result> CheckAndConsumeWorkerReadAsync(
        Guid workerTaskSid,
        Guid taskId,
        CancellationToken ct = default)
        => ConsumeFixedWindowAsync(
            [
                (BuildKey("worker-read", "sid", workerTaskSid.ToString("N")), 30),
                (BuildKey("worker-read", "task", taskId.ToString("N")), 180),
                (BuildKey("worker-read", "shared"), 1800),
            ],
            ct);

    public Task<Result> CheckAndConsumeWorkerProgressOrCompleteAsync(
        Guid workerTaskSid,
        Guid taskId,
        CancellationToken ct = default)
        => ConsumeFixedWindowAsync(
            [
                (BuildKey("worker-write", "sid", workerTaskSid.ToString("N")), 10),
                (BuildKey("worker-write", "task", taskId.ToString("N")), 40),
                (BuildKey("worker-write", "shared"), 200),
            ],
            ct);

    public Task<Result> CheckAndConsumeWorkerPhotoUploadStartAsync(
        Guid workerTaskSid,
        Guid taskId,
        CancellationToken ct = default)
        => ConsumeFixedWindowAsync(
            [
                (BuildKey("worker-photo-up", "sid", workerTaskSid.ToString("N")), 6),
                (BuildKey("worker-photo-up", "task", taskId.ToString("N")), 20),
                (BuildKey("worker-photo-up", "shared"), 100),
            ],
            ct);

    public Task<Result> CheckAndConsumeWorkerPhotoDownloadStartAsync(
        Guid workerTaskSid,
        Guid taskId,
        CancellationToken ct = default)
        => ConsumeFixedWindowAsync(
            [
                (BuildKey("worker-photo-dl", "sid", workerTaskSid.ToString("N")), 20),
                (BuildKey("worker-photo-dl", "task", taskId.ToString("N")), 80),
                (BuildKey("worker-photo-dl", "shared"), 400),
            ],
            ct);

    private const int DownloadLeaseTtlSeconds = 120;

    private const string AcquireDownloadLeaseScript = """
        local nowMs = tonumber(ARGV[4])
        local expMs = tonumber(ARGV[5])
        local leaseId = ARGV[6]
        local ttlSec = tonumber(ARGV[7])
        for i = 1, #KEYS do
            redis.call('ZREMRANGEBYSCORE', KEYS[i], '-inf', nowMs)
            local active = redis.call('ZCARD', KEYS[i])
            if active >= tonumber(ARGV[i]) then
                return 0
            end
        end
        for i = 1, #KEYS do
            redis.call('ZADD', KEYS[i], expMs, leaseId)
            redis.call('EXPIRE', KEYS[i], ttlSec)
        end
        return 1
        """;

    private const string ReleaseDownloadLeaseScript = """
        local leaseId = ARGV[1]
        for i = 1, #KEYS do
            redis.call('ZREM', KEYS[i], leaseId)
        end
        return 1
        """;

    public async Task<Result<IAsyncDisposable>> TryAcquireWorkerPhotoReadLeaseAsync(
        Guid workerTaskSid,
        Guid taskId,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var utcNow = timeProvider.GetUtcNow();
        var nowMs = utcNow.ToUnixTimeMilliseconds();
        var expMs = utcNow.AddSeconds(DownloadLeaseTtlSeconds).ToUnixTimeMilliseconds();
        var leaseId = Guid.NewGuid().ToString("N");

        RedisKey[] keys =
        [
            BuildKey("worker-dl-lease", "sid", workerTaskSid.ToString("N")),
            BuildKey("worker-dl-lease", "task", taskId.ToString("N")),
            BuildKey("worker-dl-lease", "shared"),
        ];

        RedisValue[] values =
        [
            1,
            2,
            8,
            nowMs,
            expMs,
            leaseId,
            DownloadLeaseTtlSeconds,
        ];

        try
        {
            var db = redis.GetDatabase();
            var result = await db.ScriptEvaluateAsync(AcquireDownloadLeaseScript, keys, values).WaitAsync(ct);
            if ((long)result != 1L)
            {
                return Result.Failure<IAsyncDisposable>(new WorkerPortalRateLimitRejectedError(1));
            }

            return Result.Success<IAsyncDisposable>(new RedisDownloadLease(redis, keys, leaseId, logger));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException or ObjectDisposedException or InvalidOperationException)
        {
            logger.LogWarning(ex, "Worker portal photo download lease authority is unavailable.");
            return Result.Failure<IAsyncDisposable>(WorkerPortalErrors.RateLimitUnavailable);
        }
    }

    private sealed class RedisDownloadLease(
        IConnectionMultiplexer redis,
        RedisKey[] keys,
        string leaseId,
        ILogger<RedisWorkerPortalRateLimiter> logger) : IAsyncDisposable, IDisposable
    {
        private int _released;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0)
            {
                return;
            }

            try
            {
                var db = redis.GetDatabase();
                await db.ScriptEvaluateAsync(ReleaseDownloadLeaseScript, keys, [leaseId]).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is RedisException or TimeoutException or ObjectDisposedException or InvalidOperationException)
            {
                logger.LogDebug(ex, "Best-effort CAS release of Redis download lease skipped.");
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) != 0)
            {
                return;
            }

            try
            {
                var db = redis.GetDatabase();
                db.ScriptEvaluate(ReleaseDownloadLeaseScript, keys, [leaseId]);
            }
            catch (Exception ex) when (ex is RedisException or TimeoutException or ObjectDisposedException or InvalidOperationException)
            {
                logger.LogDebug(ex, "Best-effort CAS release of Redis download lease skipped.");
            }
        }
    }

    private async Task<Result> ConsumeFixedWindowAsync(
        (string KeyBase, int Limit)[] buckets,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var utcNow = timeProvider.GetUtcNow();
        var unixSeconds = utcNow.ToUnixTimeSeconds();
        var windowBucket = unixSeconds / WindowSeconds;
        var retryAfterSeconds = Math.Max(1, WindowSeconds - (int)(unixSeconds % WindowSeconds));

        var keys = new RedisKey[buckets.Length];
        var values = new RedisValue[buckets.Length + 1];

        for (var i = 0; i < buckets.Length; i++)
        {
            keys[i] = $"{buckets[i].KeyBase}:{windowBucket.ToString(CultureInfo.InvariantCulture)}";
            values[i] = buckets[i].Limit;
        }

        values[buckets.Length] = KeyExpirySeconds;

        try
        {
            var db = redis.GetDatabase();
            var result = await db.ScriptEvaluateAsync(FixedWindowMultiBucketScript, keys, values).WaitAsync(ct);
            var allowed = (long)result == 1L;
            return allowed
                ? Result.Success()
                : Result.Failure(new WorkerPortalRateLimitRejectedError(retryAfterSeconds));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException or ObjectDisposedException or InvalidOperationException)
        {
            logger.LogWarning(ex, "Worker portal rate limiting authority is unavailable.");
            return Result.Failure(WorkerPortalErrors.RateLimitUnavailable);
        }
    }

    private string BuildKey(params string[] segments)
    {
        var prefix = string.IsNullOrWhiteSpace(redisOptions.Value.KeyPrefix)
            ? "hqscare"
            : redisOptions.Value.KeyPrefix.Trim();

        return $"{prefix}:worker-portal:rl:{string.Join(':', segments)}";
    }

    private static string SanitizeSegment(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "unknown";
        }

        return value.Trim();
    }
}
