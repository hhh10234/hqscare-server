using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace HQSCare.Infrastructure.Security;

internal sealed class RedisPasswordResetCodeService(
    IConnectionMultiplexer multiplexer,
    IOptions<RedisOptions> redisOptions)
    : IPasswordResetCodeService
{
    private const int _cooldownSeconds = 60;
    private const int _pendingTtlSeconds = 900;
    private const int _activeTtlSeconds = 600;
    private const int _lastActivatedTtlSeconds = 900;
    private const int _maxFailedAttempts = 5;

    private const string _setPendingCodeLuaScript = @"
local existingGen = redis.call('HGET', KEYS[1], 'generation')
local existingAtt = redis.call('HGET', KEYS[1], 'attempt')
local newGen = tonumber(ARGV[1])
local newAtt = tonumber(ARGV[2])

if existingGen then
    local curGen = tonumber(existingGen)
    local curAtt = tonumber(existingAtt or '0')
    if curGen > newGen or (curGen == newGen and curAtt > newAtt) then
        return 0
    end
end

local activeGen = redis.call('HGET', KEYS[2], 'generation')
if activeGen and tonumber(activeGen) >= newGen then
    return 0
end

local lastAct = redis.call('GET', KEYS[3])
if lastAct and tonumber(lastAct) >= newGen then
    return 0
end

redis.call('HMSET', KEYS[1], 'generation', ARGV[1], 'attempt', ARGV[2], 'codeHash', ARGV[3])
redis.call('EXPIRE', KEYS[1], tonumber(ARGV[4]))
return 1";

    private const string _activateCodeLuaScript = @"
local pendingGen = redis.call('HGET', KEYS[1], 'generation')
local pendingAttempt = redis.call('HGET', KEYS[1], 'attempt')
local codeHash = redis.call('HGET', KEYS[1], 'codeHash')
if not pendingGen or not codeHash then
    return 0
end
if pendingGen ~= ARGV[1] or pendingAttempt ~= ARGV[2] then
    return 0
end

local activeGen = redis.call('HGET', KEYS[2], 'generation')
if activeGen and tonumber(activeGen) > tonumber(ARGV[1]) then
    redis.call('DEL', KEYS[1])
    return 0
end

redis.call('HMSET', KEYS[2], 'generation', ARGV[1], 'codeHash', codeHash, 'failedAttempts', 0)
redis.call('EXPIRE', KEYS[2], tonumber(ARGV[3]))
redis.call('DEL', KEYS[1])
redis.call('SET', KEYS[3], ARGV[1], 'EX', tonumber(ARGV[4]))
return 1";

    private const string _clearPendingLuaScript = @"
local gen = redis.call('HGET', KEYS[1], 'generation')
local att = redis.call('HGET', KEYS[1], 'attempt')
if gen == ARGV[1] and att == ARGV[2] then
    redis.call('DEL', KEYS[1])
    return 1
end
return 0";

    private const string _verifyAndConsumeLuaScript = @"
local currentHash = redis.call('HGET', KEYS[1], 'codeHash')
if not currentHash then
    return 0
end

if currentHash == ARGV[1] then
    redis.call('DEL', KEYS[1])
    return 1
else
    local failed = redis.call('HINCRBY', KEYS[1], 'failedAttempts', 1)
    if failed >= tonumber(ARGV[2]) then
        redis.call('DEL', KEYS[1])
        return 2
    else
        return 3
    end
end";

    private const string _isGenerationActiveOrConsumedLuaScript = @"
local lastAct = redis.call('GET', KEYS[2])
if lastAct and tonumber(lastAct) >= tonumber(ARGV[1]) then
    return 1
end

local activeGen = redis.call('HGET', KEYS[1], 'generation')
if activeGen and tonumber(activeGen) == tonumber(ARGV[1]) then
    return 1
end

return 0";

    public async Task<bool> TryAcquireCooldownAsync(string normalizedEmail, CancellationToken ct = default)
    {
        var db = multiplexer.GetDatabase();
        var key = GetCooldownKey(normalizedEmail);
        return await db.StringSetAsync(key, "1", TimeSpan.FromSeconds(_cooldownSeconds), When.NotExists);
    }

    public async Task<bool> SetPendingCodeAsync(string normalizedEmail, int generation, int attemptNumber, string codeHash, CancellationToken ct = default)
    {
        var db = multiplexer.GetDatabase();
        var pendingKey = GetPendingKey(normalizedEmail);
        var activeKey = GetActiveKey(normalizedEmail);
        var lastActivatedKey = GetLastActivatedKey(normalizedEmail);

        var result = await db.ScriptEvaluateAsync(
            _setPendingCodeLuaScript,
            keys: [pendingKey, activeKey, lastActivatedKey],
            values:
            [
                generation.ToString(CultureInfo.InvariantCulture),
                attemptNumber.ToString(CultureInfo.InvariantCulture),
                codeHash,
                _pendingTtlSeconds
            ]);

        return (int)result == 1;
    }

    public async Task ClearPendingCodeAsync(string normalizedEmail, int generation, int attemptNumber, CancellationToken ct = default)
    {
        var db = multiplexer.GetDatabase();
        var key = GetPendingKey(normalizedEmail);

        await db.ScriptEvaluateAsync(
            _clearPendingLuaScript,
            keys: [key],
            values:
            [
                generation.ToString(CultureInfo.InvariantCulture),
                attemptNumber.ToString(CultureInfo.InvariantCulture)
            ]);
    }

    public async Task<bool> ActivateCodeAsync(string normalizedEmail, int generation, int attemptNumber, CancellationToken ct = default)
    {
        var db = multiplexer.GetDatabase();
        var pendingKey = GetPendingKey(normalizedEmail);
        var activeKey = GetActiveKey(normalizedEmail);
        var lastActivatedKey = GetLastActivatedKey(normalizedEmail);

        var result = await db.ScriptEvaluateAsync(
            _activateCodeLuaScript,
            keys: [pendingKey, activeKey, lastActivatedKey],
            values:
            [
                generation.ToString(CultureInfo.InvariantCulture),
                attemptNumber.ToString(CultureInfo.InvariantCulture),
                _activeTtlSeconds,
                _lastActivatedTtlSeconds
            ]);

        return (int)result == 1;
    }

    public async Task<PasswordResetVerifyResult> VerifyAndConsumeCodeAsync(string normalizedEmail, string codeHash, CancellationToken ct = default)
    {
        var db = multiplexer.GetDatabase();
        var activeKey = GetActiveKey(normalizedEmail);

        var result = await db.ScriptEvaluateAsync(
            _verifyAndConsumeLuaScript,
            keys: [activeKey],
            values:
            [
                codeHash,
                _maxFailedAttempts
            ]);

        return (int)result switch
        {
            1 => PasswordResetVerifyResult.Success,
            2 => PasswordResetVerifyResult.Exhausted,
            3 => PasswordResetVerifyResult.InvalidCode,
            _ => PasswordResetVerifyResult.NotFoundOrExpired
        };
    }

    public async Task<bool> IsGenerationActiveOrConsumedAsync(string normalizedEmail, int generation, CancellationToken ct = default)
    {
        var db = multiplexer.GetDatabase();
        var activeKey = GetActiveKey(normalizedEmail);
        var lastActivatedKey = GetLastActivatedKey(normalizedEmail);

        var result = await db.ScriptEvaluateAsync(
            _isGenerationActiveOrConsumedLuaScript,
            keys: [activeKey, lastActivatedKey],
            values:
            [
                generation.ToString(CultureInfo.InvariantCulture)
            ]);

        return (int)result == 1;
    }

    private static string GetEmailIdentifier(string normalizedEmail)
    {
        var bytes = Encoding.UTF8.GetBytes(normalizedEmail.Trim().ToLowerInvariant());
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexStringLower(hash);
    }

    private string GetCooldownKey(string normalizedEmail) =>
        $"{redisOptions.Value.KeyPrefix}:pwdreset:cooldown:{GetEmailIdentifier(normalizedEmail)}";

    private string GetPendingKey(string normalizedEmail) =>
        $"{redisOptions.Value.KeyPrefix}:pwdreset:pending:{GetEmailIdentifier(normalizedEmail)}";

    private string GetActiveKey(string normalizedEmail) =>
        $"{redisOptions.Value.KeyPrefix}:pwdreset:active:{GetEmailIdentifier(normalizedEmail)}";

    private string GetLastActivatedKey(string normalizedEmail) =>
        $"{redisOptions.Value.KeyPrefix}:pwdreset:lastactivated:{GetEmailIdentifier(normalizedEmail)}";
}
