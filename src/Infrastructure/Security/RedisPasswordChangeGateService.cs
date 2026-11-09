using HQSCare.Application.Common.Interfaces;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace HQSCare.Infrastructure.Security;

internal sealed class RedisPasswordChangeGateService(
    IConnectionMultiplexer multiplexer,
    IOptions<RedisOptions> redisOptions,
    IPasswordChangeRequirementQueries passwordChangeRequirements)
    : IPasswordChangeGateService
{
    public async Task SetMustChangePasswordAsync(Guid userId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var db = multiplexer.GetDatabase();
        var key = GetKey(userId);
        await db.StringSetAsync(key, "1");
    }

    public async Task<bool> MustChangePasswordAsync(Guid userId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var db = multiplexer.GetDatabase();
        var key = GetKey(userId);
        var redisRequirement = await db.KeyExistsAsync(key);
        var persistedRequirement = await passwordChangeRequirements.GetRequirementAsync(userId, ct);
        // Missing legacy keys must not erase a password requirement committed with the account.
        return persistedRequirement is null or true || redisRequirement;
    }

    public async Task ClearMustChangePasswordAsync(Guid userId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var db = multiplexer.GetDatabase();
        var key = GetKey(userId);
        await db.KeyDeleteAsync(key);
    }

    private string GetKey(Guid userId) =>
        $"{redisOptions.Value.KeyPrefix}:auth:must-change-pwd:{userId:N}";
}
