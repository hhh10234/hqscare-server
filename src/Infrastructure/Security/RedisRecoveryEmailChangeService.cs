using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using HQSCare.Application.Common.Interfaces;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace HQSCare.Infrastructure.Security;

internal sealed class RedisRecoveryEmailChangeService(
    IConnectionMultiplexer multiplexer,
    IOptions<RedisOptions> options,
    ISmtpEmailSender emailSender) : IRecoveryEmailChangeService
{
    private const string _prepareScript = """
        if not redis.call('SET', KEYS[2], '1', 'EX', 60, 'NX') then return 0 end
        redis.call('HMSET', KEYS[1], 'nonce', ARGV[1], 'binding', ARGV[2], 'hash', ARGV[3], 'active', '0', 'attempts', '0')
        redis.call('EXPIRE', KEYS[1], 600)
        return 1
        """;
    private const string _activateScript = """
        if redis.call('HGET', KEYS[1], 'nonce') ~= ARGV[1] then return 0 end
        redis.call('HSET', KEYS[1], 'active', '1')
        return 1
        """;
    private const string _verifyScript = """
        if redis.call('HGET', KEYS[1], 'active') ~= '1' then return 0 end
        if redis.call('HGET', KEYS[1], 'binding') == ARGV[1] and redis.call('HGET', KEYS[1], 'hash') == ARGV[2] then
            redis.call('DEL', KEYS[1])
            return 1
        end
        if redis.call('HINCRBY', KEYS[1], 'attempts', 1) >= 5 then redis.call('DEL', KEYS[1]) end
        return 0
        """;

    public async Task<bool> TrySendCodeAsync(Guid actorId, string email, byte[] rowVersion, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var db = multiplexer.GetDatabase();
        var key = GetKey(actorId);
        var nonce = Guid.NewGuid().ToString("N");
        var code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        var prepared = await db.ScriptEvaluateAsync(_prepareScript,
            [key, key + ":cooldown"], [nonce, GetBinding(email, rowVersion), Hash(code)]).WaitAsync(ct);
        if ((int)prepared != 1)
        {
            return false;
        }

        // A failed or cancelled send leaves an inactive, expiring challenge; no code can be accepted.
        await emailSender.SendRecoveryEmailChangeEmailAsync(email, code, ct);
        var activated = await db.ScriptEvaluateAsync(_activateScript, [key], [nonce]).WaitAsync(ct);
        return (int)activated == 1;
    }

    public async Task<bool> VerifyAndConsumeAsync(Guid actorId, string email, byte[] rowVersion, string code, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var result = await multiplexer.GetDatabase().ScriptEvaluateAsync(_verifyScript,
            [GetKey(actorId)], [GetBinding(email, rowVersion), Hash(code)]).WaitAsync(ct);
        return (int)result == 1;
    }

    private string GetKey(Guid actorId) => $"{options.Value.KeyPrefix}:emailchange:{{{actorId:N}}}";
    private static string GetBinding(string email, byte[] rowVersion) => Hash(email + "\n" + Convert.ToBase64String(rowVersion));
    private static string Hash(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
