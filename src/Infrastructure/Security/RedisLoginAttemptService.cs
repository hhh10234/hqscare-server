using System.Security.Cryptography;
using System.Text;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Domain.Entities;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace HQSCare.Infrastructure.Security;

internal sealed class RedisLoginAttemptService(
    IConnectionMultiplexer multiplexer,
    IOptions<RedisOptions> redisOptions,
    IOptions<LockoutOptions> lockoutOptions,
    TimeProvider timeProvider)
    : ILoginAttemptService
{
    public int LockoutMinutes => lockoutOptions.Value.LockoutMinutes;

    private const string _recordFailureLuaScript = @"
local existingLockout = redis.call('GET', KEYS[2])
if existingLockout then
    return {2, existingLockout}
end

local current = redis.call('INCR', KEYS[1])
redis.call('SET', KEYS[3], ARGV[5], 'EX', ARGV[6])
if current == 1 then
    redis.call('EXPIRE', KEYS[1], ARGV[2])
end

if current >= tonumber(ARGV[1]) then
    redis.call('SET', KEYS[2], ARGV[4], 'EX', ARGV[3])
    redis.call('DEL', KEYS[1])
    return {1, ARGV[4]}
end

return {0}";

    public async Task<bool> IsLockedOutAsync(string normalizedUsername, CancellationToken ct = default)
    {
        var db = multiplexer.GetDatabase();
        var usernameHash = ComputeUsernameHash(normalizedUsername);
        var lockoutKey = GetLockoutKey(usernameHash);

        return await db.KeyExistsAsync(lockoutKey);
    }

    public async Task<LoginFailureResult> RecordFailureAsync(string normalizedUsername, CancellationToken ct = default)
    {
        var db = multiplexer.GetDatabase();
        var usernameHash = ComputeUsernameHash(normalizedUsername);
        var failKey = GetFailKey(usernameHash);
        var lockoutKey = GetLockoutKey(usernameHash);

        var options = lockoutOptions.Value;
        var failureWindowSeconds = options.FailureWindowMinutes * 60;
        var lockoutDurationSeconds = options.LockoutMinutes * 60;

        var utcNow = timeProvider.GetUtcNow();
        var lockoutEnd = utcNow.AddSeconds(lockoutDurationSeconds);
        var lockoutEndUnixMs = lockoutEnd.ToUnixTimeMilliseconds();

        var result = await db.ScriptEvaluateAsync(
            _recordFailureLuaScript,
            keys: [failKey, lockoutKey, GetGenerationKey(usernameHash)],
            values: [
                options.MaxFailedAttempts,
                failureWindowSeconds,
                lockoutDurationSeconds,
                lockoutEndUnixMs,
                Guid.NewGuid().ToString("N"),
                Math.Max(failureWindowSeconds, lockoutDurationSeconds)
            ]);

        var results = (RedisResult[]?)result;
        if (results is null || results.Length == 0)
        {
            return LoginFailureResult.Counted();
        }

        var code = (long)results[0];
        if (code == 1)
        {
            if (results.Length > 1 && long.TryParse(results[1].ToString(), out var unixMs))
            {
                return LoginFailureResult.LockedNow(DateTimeOffset.FromUnixTimeMilliseconds(unixMs));
            }

            return LoginFailureResult.LockedNow(lockoutEnd);
        }

        if (code == 2)
        {
            if (results.Length > 1 && long.TryParse(results[1].ToString(), out var unixMs))
            {
                return LoginFailureResult.AlreadyLocked(DateTimeOffset.FromUnixTimeMilliseconds(unixMs));
            }

            return LoginFailureResult.AlreadyLocked(lockoutEnd);
        }

        return LoginFailureResult.Counted();
    }

    public async Task ResetAsync(string normalizedUsername, CancellationToken ct = default)
    {
        var db = multiplexer.GetDatabase();
        var usernameHash = ComputeUsernameHash(normalizedUsername);
        var failKey = GetFailKey(usernameHash);

        ct.ThrowIfCancellationRequested();
        await db.ScriptEvaluateAsync(_resetLuaScript,
            keys: [failKey, GetGenerationKey(usernameHash)],
            values: [Guid.NewGuid().ToString("N"),
                Math.Max(lockoutOptions.Value.FailureWindowMinutes, lockoutOptions.Value.LockoutMinutes) * 60]);
    }

    private const string _resetLuaScript = @"
local deleted = redis.call('DEL', KEYS[1])
if deleted > 0 then
    redis.call('SET', KEYS[2], ARGV[1], 'EX', ARGV[2])
end
return deleted";

    private const string _tryUnlockLuaScript = @"
if redis.call('EXISTS', KEYS[2]) == 0 then
    return 0
end
redis.call('DEL', KEYS[1], KEYS[2])
redis.call('SET', KEYS[3], ARGV[1], 'EX', ARGV[2])
return 1";

    public async Task<bool> TryUnlockAsync(string normalizedUsername, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var db = multiplexer.GetDatabase();
        var usernameHash = ComputeUsernameHash(normalizedUsername);
        var failKey = GetFailKey(usernameHash);
        var lockoutKey = GetLockoutKey(usernameHash);

        var result = await db.ScriptEvaluateAsync(_tryUnlockLuaScript,
            keys: [failKey, lockoutKey, GetGenerationKey(usernameHash)],
            values: [Guid.NewGuid().ToString("N"),
                Math.Max(lockoutOptions.Value.FailureWindowMinutes, lockoutOptions.Value.LockoutMinutes) * 60]);
        return (long)result == 1;
    }

    private static string ComputeUsernameHash(string normalizedUsername)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(User.NormalizeUsername(normalizedUsername)));
        return Convert.ToHexString(bytes);
    }

    private string GetFailKey(string usernameHash) =>
        $"{redisOptions.Value.KeyPrefix}:auth:login-fail:{usernameHash}";

    private string GetLockoutKey(string usernameHash) =>
        $"{redisOptions.Value.KeyPrefix}:auth:lockout:{usernameHash}";

    private string GetGenerationKey(string usernameHash) =>
        $"{redisOptions.Value.KeyPrefix}:auth:login-generation:{usernameHash}";
}
