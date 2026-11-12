using System.Security.Cryptography;
using System.Text;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;
using StackExchange.Redis;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
public sealed class ConditionalUnlockIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;
    private string _prefix = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _prefix = $"hqscare:test:conditional-unlock:{Guid.NewGuid():N}";
        _factory = new CustomWebApplicationFactory(redisKeyPrefix: _prefix);
    }

    [OneTimeTearDown]
    public void OneTimeTearDown() => _factory.Dispose();

    [Test]
    public async Task TryUnlock_WhenRequestsCompete_OnlyOneWinsAndBothKeysAreRemoved()
    {
        using var scope = _factory.Services.CreateScope();
        var attempts = scope.ServiceProvider.GetRequiredService<ILoginAttemptService>();
        var database = scope.ServiceProvider.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        var username = $"unlock_{Guid.NewGuid():N}";
        await LockAsync(attempts, username);
        var (failKey, lockKey) = Keys(username);
        await database.StringSetAsync(failKey, 2, TimeSpan.FromMinutes(1));

        var results = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => attempts.TryUnlockAsync(username, CancellationToken.None)));

        Assert.That(results.Count(won => won), Is.EqualTo(1));
        Assert.That(await database.KeyExistsAsync(lockKey), Is.False);
        Assert.That(await database.KeyExistsAsync(failKey), Is.False);
        Assert.That(await attempts.TryUnlockAsync(username, CancellationToken.None), Is.False);
    }

    [Test]
    public async Task TryUnlock_WhenOnlyFailureCounterExists_ReturnsFalseAndPreservesCounter()
    {
        using var scope = _factory.Services.CreateScope();
        var attempts = scope.ServiceProvider.GetRequiredService<ILoginAttemptService>();
        var database = scope.ServiceProvider.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        var username = $"counter_{Guid.NewGuid():N}";
        await attempts.RecordFailureAsync(username, CancellationToken.None);
        var (failKey, _) = Keys(username);

        Assert.That(await attempts.TryUnlockAsync(username, CancellationToken.None), Is.False);
        Assert.That((int)await database.StringGetAsync(failKey), Is.EqualTo(1));
    }

    [Test]
    public async Task TryUnlock_WhenLockExpiresBeforeTransition_ReturnsFalse()
    {
        using var scope = _factory.Services.CreateScope();
        var attempts = scope.ServiceProvider.GetRequiredService<ILoginAttemptService>();
        var database = scope.ServiceProvider.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        var username = $"expired_{Guid.NewGuid():N}";
        await LockAsync(attempts, username);
        var (_, lockKey) = Keys(username);
        await database.KeyExpireAsync(lockKey, TimeSpan.Zero);

        Assert.That(await attempts.TryUnlockAsync(username, CancellationToken.None), Is.False);
    }

    [Test]
    public void TryUnlock_WhenCancelledBeforeDispatch_DoesNotIssueTransition()
    {
        using var scope = _factory.Services.CreateScope();
        var attempts = scope.ServiceProvider.GetRequiredService<ILoginAttemptService>();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.That(async () => await attempts.TryUnlockAsync($"cancel_{Guid.NewGuid():N}", cancellation.Token),
            Throws.InstanceOf<OperationCanceledException>());
    }

    private (RedisKey FailKey, RedisKey LockKey) Keys(string username)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(username.ToLowerInvariant())));
        return ($"{_prefix}:auth:login-fail:{hash}", $"{_prefix}:auth:lockout:{hash}");
    }

    private static async Task LockAsync(ILoginAttemptService attempts, string username)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            await attempts.RecordFailureAsync(username, CancellationToken.None);
            if (await attempts.IsLockedOutAsync(username, CancellationToken.None))
            {
                return;
            }
        }

        Assert.Fail("The configured lockout threshold was not reached.");
    }
}
