using System.Globalization;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Options;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace HQSCare.Infrastructure.Security;

internal sealed class RedisTokenRevocationService(
    IConnectionMultiplexer multiplexer,
    IOptions<RedisOptions> redisOptions,
    IOptions<TokenOptions> tokenOptions)
    : ITokenRevocationService
{
    private int TtlSeconds => tokenOptions.Value.RefreshTokenDays * 24 * 60 * 60;

    private const string _monotonicUpdateLuaScript = @"
local current = redis.call('GET', KEYS[1])
if not current or tonumber(ARGV[1]) > tonumber(current) then
    redis.call('SET', KEYS[1], ARGV[1], 'EX', ARGV[2])
    return 1
end
return 0";

    public async Task<bool> IsRevokedAsync(Guid userId, DateTimeOffset tokenCreatedAt, CancellationToken ct = default)
    {
        var db = multiplexer.GetDatabase();
        var key = GetRevocationKey(userId);

        var value = await db.StringGetAsync(key);
        if (!value.HasValue)
        {
            return false;
        }

        if (long.TryParse(value.ToString(), out var cutoffUnixMs))
        {
            return tokenCreatedAt.ToUnixTimeMilliseconds() <= cutoffUnixMs;
        }

        return false;
    }

    public async Task RevokeAllAsync(Guid userId, DateTimeOffset revokedAt, CancellationToken ct = default)
    {
        var db = multiplexer.GetDatabase();
        var key = GetRevocationKey(userId);
        var cutoffUnixMs = revokedAt.ToUnixTimeMilliseconds();

        await db.ScriptEvaluateAsync(
            _monotonicUpdateLuaScript,
            keys: [key],
            values: [cutoffUnixMs, TtlSeconds]);
    }

    public async Task RevokeSessionAsync(Guid userId, Guid sessionId, DateTimeOffset revokedAt, CancellationToken ct = default)
    {
        var db = multiplexer.GetDatabase();
        var key = GetSessionRevokedKey(userId, sessionId);
        var revokedAtUnixMs = revokedAt.ToUnixTimeMilliseconds();
        await db.StringSetAsync(key, revokedAtUnixMs.ToString(CultureInfo.InvariantCulture), TimeSpan.FromSeconds(TtlSeconds));
    }

    public async Task<bool> IsSessionRevokedAsync(Guid userId, Guid sessionId, CancellationToken ct = default)
    {
        var db = multiplexer.GetDatabase();
        var key = GetSessionRevokedKey(userId, sessionId);
        return await db.KeyExistsAsync(key);
    }

    public async Task<bool> IsAccessTokenRevokedAsync(Guid userId, Guid sessionId, long iatMs, CancellationToken ct = default)
    {
        var db = multiplexer.GetDatabase();
        var cutoffKey = (RedisKey)GetRevocationKey(userId);
        var sessionKey = (RedisKey)GetSessionRevokedKey(userId, sessionId);

        var values = await db.StringGetAsync([cutoffKey, sessionKey]);
        var cutoffValue = values[0];
        var sessionValue = values[1];

        if (sessionValue.HasValue)
        {
            return true;
        }

        if (cutoffValue.HasValue && long.TryParse(cutoffValue.ToString(), out var cutoffUnixMs))
        {
            if (iatMs <= cutoffUnixMs)
            {
                return true;
            }
        }

        return false;
    }

    private string GetRevocationKey(Guid userId) =>
        $"{redisOptions.Value.KeyPrefix}:auth:refresh-revoked-before:{userId:D}";

    private string GetSessionRevokedKey(Guid userId, Guid sessionId) =>
        $"{redisOptions.Value.KeyPrefix}:auth:session-revoked:{userId:D}:{sessionId:D}";
}
