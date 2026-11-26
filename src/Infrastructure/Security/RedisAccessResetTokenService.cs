using HQSCare.Application.Common.Interfaces;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace HQSCare.Infrastructure.Security;

// One hash per account: a newer reset overwrites the older challenge, so only the latest link can work.
internal sealed class RedisAccessResetTokenService(IConnectionMultiplexer multiplexer, IOptions<RedisOptions> options)
    : IAccessResetTokenService
{
    private const int LifetimeSeconds = 30 * 60;
    private const string _issueScript = """
        redis.call('DEL', KEYS[1])
        redis.call('HMSET', KEYS[1], 'hash', ARGV[1], 'binding', ARGV[2], 'active', '0')
        redis.call('EXPIRE', KEYS[1], ARGV[3])
        return 1
        """;
    private const string _activateScript = """
        if redis.call('HGET', KEYS[1], 'hash') ~= ARGV[1] then return 0 end
        redis.call('HSET', KEYS[1], 'active', '1')
        return 1
        """;
    private const string _discardScript = """
        if redis.call('HGET', KEYS[1], 'hash') ~= ARGV[1] then return 0 end
        redis.call('DEL', KEYS[1])
        return 1
        """;
    private const string _findScript = """
        if redis.call('HGET', KEYS[1], 'hash') ~= ARGV[1] or redis.call('HGET', KEYS[1], 'active') ~= '1' then return false end
        return redis.call('HGET', KEYS[1], 'binding')
        """;
    private const string _consumeScript = """
        if redis.call('HGET', KEYS[1], 'hash') ~= ARGV[1] or redis.call('HGET', KEYS[1], 'active') ~= '1' then return 0 end
        redis.call('DEL', KEYS[1])
        return 1
        """;

    public Task IssueAsync(Guid userId, string tokenHash, string binding, CancellationToken ct = default)
        => EvaluateAsync(_issueScript, userId, ct, tokenHash, binding, LifetimeSeconds);

    public Task ActivateAsync(Guid userId, string tokenHash, CancellationToken ct = default)
        => EvaluateAsync(_activateScript, userId, ct, tokenHash);

    public Task DiscardAsync(Guid userId, string tokenHash, CancellationToken ct = default)
        => EvaluateAsync(_discardScript, userId, ct, tokenHash);

    public async Task<string?> FindActiveBindingAsync(Guid userId, string tokenHash, CancellationToken ct = default)
    {
        var result = await EvaluateAsync(_findScript, userId, ct, tokenHash);
        return result.IsNull ? null : (string?)result;
    }

    public async Task<bool> TryConsumeAsync(Guid userId, string tokenHash, CancellationToken ct = default)
        => (int)await EvaluateAsync(_consumeScript, userId, ct, tokenHash) == 1;

    private Task<RedisResult> EvaluateAsync(string script, Guid userId, CancellationToken ct, params RedisValue[] args)
    {
        ct.ThrowIfCancellationRequested();
        return multiplexer.GetDatabase().ScriptEvaluateAsync(script, [GetKey(userId)], args).WaitAsync(ct);
    }

    private string GetKey(Guid userId) => $"{options.Value.KeyPrefix}:accessreset:{{{userId:N}}}";
}
