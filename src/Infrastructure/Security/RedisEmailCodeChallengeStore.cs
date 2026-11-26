using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace HQSCare.Infrastructure.Security;

// Shared six-digit mailbox challenge: one challenge per actor and purpose, bound to email and row version.
// A challenge started by a representative is bound to the account and email only: the owner must sign in to
// confirm it, and signing in changes the row version (decision E2, revised 2026-11-26).
internal sealed class RedisEmailCodeChallengeStore(IConnectionMultiplexer multiplexer, IOptions<RedisOptions> options)
{
    private const string _prepareScript = """
        if not redis.call('SET', KEYS[2], '1', 'EX', 60, 'NX') then return 0 end
        redis.call('HMSET', KEYS[1], 'nonce', ARGV[1], 'binding', ARGV[2], 'hash', ARGV[3], 'active', '0', 'attempts', '0', 'initiator', ARGV[4])
        redis.call('EXPIRE', KEYS[1], 600)
        return 1
        """;
    private const string _activateScript = """
        if redis.call('HGET', KEYS[1], 'nonce') ~= ARGV[1] then return 0 end
        redis.call('HSET', KEYS[1], 'active', '1')
        return 1
        """;
    private const string _verifyScript = """
        if redis.call('HGET', KEYS[1], 'active') ~= '1' then return {0, ''} end
        local binding = redis.call('HGET', KEYS[1], 'binding')
        local initiated = (redis.call('HGET', KEYS[1], 'initiator') or '') ~= ''
        if (binding == ARGV[1] or (initiated and binding == ARGV[3])) and redis.call('HGET', KEYS[1], 'hash') == ARGV[2] then
            local initiator = redis.call('HGET', KEYS[1], 'initiator') or ''
            redis.call('DEL', KEYS[1])
            return {1, initiator}
        end
        if redis.call('HINCRBY', KEYS[1], 'attempts', 1) >= 5 then redis.call('DEL', KEYS[1]) end
        return {0, ''}
        """;

    public async Task<bool> TrySendCodeAsync(
        string purpose,
        Guid actorId,
        string email,
        byte[] rowVersion,
        Func<string, CancellationToken, Task> sendCode,
        CancellationToken ct,
        Guid? initiatedBy = null)
    {
        ct.ThrowIfCancellationRequested();
        var db = multiplexer.GetDatabase();
        var key = GetKey(purpose, actorId);
        var nonce = Guid.NewGuid().ToString("N");
        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        var prepared = await db.ScriptEvaluateAsync(_prepareScript,
            [key, key + ":cooldown"],
            [nonce, initiatedBy is null ? GetBinding(email, rowVersion) : GetEmailOnlyBinding(email), Hash(code), initiatedBy?.ToString("N") ?? string.Empty]).WaitAsync(ct);
        if ((int)prepared != 1)
        {
            return false;
        }

        // A failed or cancelled send leaves an inactive, expiring challenge; no code can be accepted.
        await sendCode(code, ct);
        var activated = await db.ScriptEvaluateAsync(_activateScript, [key], [nonce]).WaitAsync(ct);
        return (int)activated == 1;
    }

    public async Task<(bool IsValid, Guid? InitiatedBy)> VerifyAndConsumeAsync(
        string purpose,
        Guid actorId,
        string email,
        byte[] rowVersion,
        string code,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var result = (RedisResult[])(await multiplexer.GetDatabase().ScriptEvaluateAsync(_verifyScript,
            [GetKey(purpose, actorId)], [GetBinding(email, rowVersion), Hash(code), GetEmailOnlyBinding(email)]).WaitAsync(ct))!;
        var isValid = (int)result[0] == 1;
        var initiator = (string?)result[1];
        return (isValid, isValid && Guid.TryParseExact(initiator, "N", out var id) ? id : null);
    }

    private string GetKey(string purpose, Guid actorId) => $"{options.Value.KeyPrefix}:{purpose}:{{{actorId:N}}}";
    private static string GetBinding(string email, byte[] rowVersion) => Hash(email + "\n" + Convert.ToBase64String(rowVersion));
    private static string GetEmailOnlyBinding(string email) => Hash("initiated\n" + email);
    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
