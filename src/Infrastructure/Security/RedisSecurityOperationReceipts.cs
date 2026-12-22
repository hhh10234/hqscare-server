using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using HQSCare.Application.Common.Options;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace HQSCare.Infrastructure.Security;

internal sealed class RedisSecurityOperationReceipts(
    IConnectionMultiplexer multiplexer,
    IOptions<RedisOptions> redisOptions,
    IOptions<TokenOptions> tokenOptions,
    TimeProvider timeProvider)
{
    private static readonly TimeSpan _commandBudget = TimeSpan.FromSeconds(5);
    private const long _maximumReceiptMilliseconds = 30L * 24 * 60 * 60 * 1000;

    private const string _validationLua = """
        local function keyType(key)
            return redis.call('TYPE', key).ok
        end
        local function validString(key)
            local kind = keyType(key)
            return kind == 'none' or kind == 'string'
        end
        local function validExpiringInteger(key)
            if keyType(key) == 'none' then return true end
            if keyType(key) ~= 'string' then return false end
            local value = redis.call('GET', key)
            return string.match(value, '^%d+$') ~= nil
                and tonumber(value) <= 9007199254740991
                and redis.call('PTTL', key) > 0
        end
        local function replay(key, binding)
            if not validString(key) then
                return redis.error_reply('Invalid security operation receipt type')
            end
            local receipt = redis.call('GET', key)
            if receipt then
                if redis.call('PTTL', key) <= 0 then
                    return redis.error_reply('Invalid security operation receipt expiry')
                end
                if receipt ~= binding .. 'Applied' and receipt ~= binding .. 'NoChange' then
                    return redis.error_reply('Invalid security operation receipt binding')
                end
                return receipt
            end
            return false
        end
        """;

    private const string _snapshotUnlockLua = _validationLua + """

        local existing = replay(KEYS[1], ARGV[1])
        if type(existing) == 'table' then return existing end
        if existing then return {existing} end
        if not validExpiringInteger(KEYS[2]) or not validExpiringInteger(KEYS[3]) or not validString(KEYS[4]) then
            return redis.error_reply('Invalid login security state')
        end
        return {'', redis.call('GET', KEYS[4]) or '', redis.call('GET', KEYS[2]) or '', redis.call('GET', KEYS[3]) or ''}
        """;

    private const string _unlockLua = _validationLua + """

        local existing = replay(KEYS[1], ARGV[1])
        if existing then return existing end
        local ttl = tonumber(ARGV[2])
        if not ttl or ttl < 1 or ttl > 2592000000 or ttl ~= math.floor(ttl) then
            return redis.error_reply('Invalid security operation receipt TTL')
        end
        if not validExpiringInteger(KEYS[2]) or not validExpiringInteger(KEYS[3]) then
            return redis.error_reply('Invalid login security state')
        end
        if ARGV[3] ~= '0' and ARGV[3] ~= '1' then
            return redis.error_reply('Invalid security operation reset mode')
        end
        if not validString(KEYS[4]) then
            return redis.error_reply('Invalid login security generation')
        end
        -- A client timeout cannot cancel this script. Fence even its first late execution,
        -- including an ABA counter/lock value restored by subsequent login attempts.
        local unchanged = (redis.call('GET', KEYS[4]) or '') == ARGV[4]
            and (redis.call('GET', KEYS[2]) or '') == ARGV[5]
            and (redis.call('GET', KEYS[3]) or '') == ARGV[6]
        local outcome = 'NoChange'
        if unchanged and (redis.call('EXISTS', KEYS[3]) == 1 or ARGV[3] == '1') then
            local deleted = redis.call('DEL', KEYS[2], KEYS[3])
            if deleted > 0 then
                redis.call('SET', KEYS[4], ARGV[7], 'PX', ARGV[2])
                outcome = 'Applied'
            end
        end
        local receipt = ARGV[1] .. outcome
        -- Never publish success before mutation. An exceptional write failure leaves no proof,
        -- so the durable coordinator must retain Unknown rather than retrying the mutation.
        redis.call('SET', KEYS[1], receipt, 'PX', ARGV[2])
        return receipt
        """;

    private const string _revokeLua = _validationLua + """

        local existing = replay(KEYS[1], ARGV[1])
        if existing then return existing end
        local ttl = tonumber(ARGV[2])
        local cutoff = tonumber(ARGV[3])
        local revocationTtl = tonumber(ARGV[4])
        if not ttl or ttl < 1 or ttl > 2592000000 or ttl ~= math.floor(ttl)
            or not cutoff or cutoff < 0 or cutoff > 9007199254740991 or cutoff ~= math.floor(cutoff)
            or not revocationTtl or revocationTtl < 1 or revocationTtl > 2592000
            or revocationTtl ~= math.floor(revocationTtl) then
            return redis.error_reply('Invalid security operation expiry or cutoff')
        end
        if not validExpiringInteger(KEYS[2]) then
            return redis.error_reply('Invalid token revocation state')
        end
        local current = redis.call('GET', KEYS[2])
        local outcome = 'NoChange'
        if not current or cutoff > tonumber(current) then
            redis.call('SET', KEYS[2], ARGV[3], 'EX', ARGV[4])
            outcome = 'Applied'
        end
        local receipt = ARGV[1] .. outcome
        redis.call('SET', KEYS[1], receipt, 'PX', ARGV[2])
        return receipt
        """;

    private const string _readLua = """
        local kind = redis.call('TYPE', KEYS[1]).ok
        if kind == 'none' then return false end
        if kind ~= 'string' or redis.call('PTTL', KEYS[1]) <= 0 then
            return redis.error_reply('Invalid security operation receipt type or expiry')
        end
        return redis.call('GET', KEYS[1])
        """;

    // False requires an existing lock; true is reset-access and clears even a lone failure counter.
    // Cancellation only bounds the wait: Redis may still execute a script already queued.
    public async Task<SecurityOperationState> UnlockAsync(
        Guid operationId,
        Guid targetUserId,
        string normalizedUsername,
        bool resetFailureCounterWhenUnlocked,
        TimeSpan receiptTtl,
        CancellationToken ct)
    {
        ValidateIdentifiers(operationId, targetUserId);
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedUsername);
        var ttl = ReceiptMilliseconds(receiptTtl);
        var usernameHash = Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(User.NormalizeUsername(normalizedUsername))));
        var mode = resetFailureCounterWhenUnlocked ? "1" : "0";
        var binding = $"{usernameHash}:{mode}";
        var prefix = ReceiptPrefix(operationId, targetUserId, SecurityOperationStep.Unlock, binding);
        RedisKey[] keys = [ReceiptKey(operationId, targetUserId, SecurityOperationStep.Unlock),
            $"{KeyPrefix}:auth:login-fail:{usernameHash}", $"{KeyPrefix}:auth:lockout:{usernameHash}",
            $"{KeyPrefix}:auth:login-generation:{usernameHash}"];
        ct.ThrowIfCancellationRequested();
        var database = multiplexer.GetDatabase();
        var snapshotResult = await database.ScriptEvaluateAsync(_snapshotUnlockLua, keys, [prefix])
            .WaitAsync(_commandBudget, ct);
        var snapshot = (RedisResult[]?)snapshotResult;
        if (snapshot is not { Length: 1 or 4 })
        {
            throw new InvalidOperationException("The login security snapshot is invalid.");
        }

        if (snapshot.Length == 1)
        {
            return ParseReceipt(snapshot[0].ToString(), operationId, targetUserId, SecurityOperationStep.Unlock, binding);
        }

        ct.ThrowIfCancellationRequested();
        var result = await database.ScriptEvaluateAsync(_unlockLua, keys,
            [prefix, ttl, mode, snapshot[1].ToString(), snapshot[2].ToString(), snapshot[3].ToString(),
                Guid.NewGuid().ToString("N")]).WaitAsync(_commandBudget, ct);
        return ParseReceipt(result.ToString(), operationId, targetUserId, SecurityOperationStep.Unlock, binding);
    }

    public async Task<SecurityOperationState> RevokeAsync(
        Guid operationId,
        Guid targetUserId,
        DateTimeOffset fixedCutoff,
        TimeSpan receiptTtl,
        CancellationToken ct)
    {
        ValidateIdentifiers(operationId, targetUserId);
        var ttl = ReceiptMilliseconds(receiptTtl);
        if (fixedCutoff < DateTimeOffset.UnixEpoch || fixedCutoff > timeProvider.GetUtcNow())
        {
            throw new ArgumentOutOfRangeException(nameof(fixedCutoff), "The revocation cutoff must not be negative or in the future.");
        }

        var days = tokenOptions.Value.RefreshTokenDays;
        if (days is < 1 or > 30)
        {
            throw new InvalidOperationException("Auth:Tokens:RefreshTokenDays must be between 1 and 30.");
        }

        var binding = fixedCutoff.UtcTicks.ToString(CultureInfo.InvariantCulture);
        var prefix = ReceiptPrefix(operationId, targetUserId, SecurityOperationStep.Revocation, binding);
        ct.ThrowIfCancellationRequested();
        var result = await multiplexer.GetDatabase().ScriptEvaluateAsync(_revokeLua,
            keys: [ReceiptKey(operationId, targetUserId, SecurityOperationStep.Revocation),
                $"{KeyPrefix}:auth:refresh-revoked-before:{targetUserId:D}"],
            values: [prefix, ttl, fixedCutoff.ToUnixTimeMilliseconds(), days * 24 * 60 * 60])
            .WaitAsync(_commandBudget, ct);
        return ParseReceipt(result.ToString(), operationId, targetUserId, SecurityOperationStep.Revocation, binding);
    }

    // Diagnostic lookup only; reconciliation must use a bound read against immutable SQL inputs.
    // Legacy login keys are not hash-tagged, so these multi-key scripts do not support Redis Cluster.
    public async Task<SecurityOperationState?> ReadAsync(
        Guid operationId,
        Guid targetUserId,
        SecurityOperationStep step,
        CancellationToken ct)
    {
        ValidateIdentifiers(operationId, targetUserId);
        ValidateStep(step);
        ct.ThrowIfCancellationRequested();
        var result = await multiplexer.GetDatabase().ScriptEvaluateAsync(_readLua,
            keys: [ReceiptKey(operationId, targetUserId, step)]).WaitAsync(_commandBudget, ct);
        return result.IsNull ? null : ParseReceipt(result.ToString(), operationId, targetUserId, step, null);
    }

    public async Task<SecurityOperationState?> ReadUnlockAsync(
        Guid operationId,
        Guid targetUserId,
        string normalizedUsername,
        bool resetFailureCounterWhenUnlocked,
        CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(normalizedUsername);
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(User.NormalizeUsername(normalizedUsername))));
        var binding = $"{hash}:{(resetFailureCounterWhenUnlocked ? "1" : "0")}";
        return await ReadBoundAsync(operationId, targetUserId, SecurityOperationStep.Unlock, binding, ct);
    }

    public async Task<SecurityOperationState?> ReadRevocationAsync(
        Guid operationId,
        Guid targetUserId,
        DateTimeOffset fixedCutoff,
        CancellationToken ct)
    {
        var binding = fixedCutoff.UtcTicks.ToString(CultureInfo.InvariantCulture);
        return await ReadBoundAsync(operationId, targetUserId, SecurityOperationStep.Revocation, binding, ct);
    }

    private async Task<SecurityOperationState?> ReadBoundAsync(
        Guid operationId, Guid targetUserId, SecurityOperationStep step, string binding, CancellationToken ct)
    {
        ValidateIdentifiers(operationId, targetUserId);
        ct.ThrowIfCancellationRequested();
        var result = await multiplexer.GetDatabase().ScriptEvaluateAsync(_readLua,
            keys: [ReceiptKey(operationId, targetUserId, step)]).WaitAsync(_commandBudget, ct);
        return result.IsNull ? null : ParseReceipt(result.ToString(), operationId, targetUserId, step, binding);
    }

    private string KeyPrefix
    {
        get
        {
            var prefix = redisOptions.Value.KeyPrefix;
            if (string.IsNullOrWhiteSpace(prefix))
            {
                throw new InvalidOperationException("Redis:KeyPrefix must not be empty.");
            }

            return prefix;
        }
    }

    private string ReceiptKey(Guid operationId, Guid targetUserId, SecurityOperationStep step) =>
        $"{KeyPrefix}:auth:security-operation:{targetUserId:D}:{operationId:D}:{step}";

    private static string ReceiptPrefix(Guid operationId, Guid targetUserId, SecurityOperationStep step, string binding) =>
        $"1|{operationId:D}|{targetUserId:D}|{step}|{binding}|";

    private static SecurityOperationState ParseReceipt(
        string receipt,
        Guid operationId,
        Guid targetUserId,
        SecurityOperationStep step,
        string? expectedBinding)
    {
        var parts = receipt.Split('|');
        if (parts.Length != 6 || parts[0] != "1"
            || parts[1] != operationId.ToString("D") || parts[2] != targetUserId.ToString("D")
            || parts[3] != step.ToString() || !ValidBinding(parts[4], step)
            || (expectedBinding is not null && parts[4] != expectedBinding)
            || (parts[5] != nameof(SecurityOperationState.Applied) && parts[5] != nameof(SecurityOperationState.NoChange)))
        {
            throw new InvalidOperationException("The security operation receipt is invalid or inconsistent.");
        }

        return parts[5] == nameof(SecurityOperationState.Applied) ? SecurityOperationState.Applied : SecurityOperationState.NoChange;
    }

    private static bool ValidBinding(string binding, SecurityOperationStep step)
    {
        if (step == SecurityOperationStep.Unlock)
        {
            return binding.Length == 66 && binding[64] == ':' && binding[65] is '0' or '1'
                && binding.AsSpan(0, 64).ContainsAnyExcept("0123456789ABCDEF".AsSpan()) == false;
        }

        return long.TryParse(binding, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            && ticks >= DateTimeOffset.UnixEpoch.UtcTicks && ticks <= DateTimeOffset.MaxValue.UtcTicks
            && binding == ticks.ToString(CultureInfo.InvariantCulture);
    }

    private static long ReceiptMilliseconds(TimeSpan ttl)
    {
        if (ttl.Ticks < TimeSpan.TicksPerMillisecond || ttl.Ticks % TimeSpan.TicksPerMillisecond != 0
            || ttl.TotalMilliseconds > _maximumReceiptMilliseconds)
        {
            throw new ArgumentOutOfRangeException(nameof(ttl), "Receipt TTL must be whole milliseconds between 1 millisecond and 30 days.");
        }

        return ttl.Ticks / TimeSpan.TicksPerMillisecond;
    }

    private static void ValidateIdentifiers(Guid operationId, Guid targetUserId)
    {
        if (operationId == Guid.Empty || targetUserId == Guid.Empty)
        {
            throw new ArgumentException("Security operation and target identifiers must not be empty.");
        }
    }

    private static void ValidateStep(SecurityOperationStep step)
    {
        if (step is not SecurityOperationStep.Unlock and not SecurityOperationStep.Revocation)
        {
            throw new ArgumentOutOfRangeException(nameof(step), "The security operation step is invalid.");
        }
    }
}
