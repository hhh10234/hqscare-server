using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Options;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Security;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using StackExchange.Redis;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
[NonParallelizable]
public sealed class SecurityOperationReceiptTests
{
    private static readonly TimeSpan _ttl = TimeSpan.FromMinutes(2);
    private static readonly DateTimeOffset _now = new(2026, 11, 9, 10, 0, 0, TimeSpan.Zero);
    private ConnectionMultiplexer _connection = null!;
    private IDatabase _database = null!;
    private object _adapter = null!;
    private string _prefix = null!;
    private string _username = null!;
    private Guid _target;
    private List<RedisKey> _keys = null!;

    [OneTimeSetUp]
    public async Task ConnectAsync()
    {
        var configuration = ConfigurationOptions.Parse(CustomWebApplicationFactory.GetIntegrationRedisEndpoint());
        configuration.AbortOnConnectFail = true;
        configuration.ConnectTimeout = 5000;
        configuration.SyncTimeout = 5000;
        configuration.AsyncTimeout = 5000;
        _connection = await ConnectionMultiplexer.ConnectAsync(configuration);
        _database = _connection.GetDatabase();
    }

    [SetUp]
    public void SetUp()
    {
        _prefix = $"hqscare:test:security-operation:{Guid.NewGuid():N}";
        _username = $"receipt_{Guid.NewGuid():N}";
        _target = Guid.NewGuid();
        _keys = [];
        GenerationKey();
        var adapterType = typeof(RedisOptions).Assembly.GetType("HQSCare.Infrastructure.Security.RedisSecurityOperationReceipts", true)!;
        // No production visibility change is needed solely to test the internal adapter.
        _adapter = Activator.CreateInstance(adapterType, _connection,
            Options.Create(new RedisOptions { KeyPrefix = _prefix }),
            Options.Create(new TokenOptions { RefreshTokenDays = 7 }), new FakeTimeProvider(_now))!;
    }

    [TearDown]
    public async Task CleanNamespaceAsync()
    {
        if (_keys.Count > 0)
        {
            await _database.KeyDeleteAsync(_keys.ToArray());
        }
    }

    [OneTimeTearDown]
    public void Disconnect() => _connection.Dispose();

    [Test]
    public async Task Unlock_ReplayedAfterRelock_PreservesNewLockAndFailureCount()
    {
        var operation = Operation(SecurityOperationStep.Unlock);
        await LockAsync();
        Assert.That(await UnlockAsync(operation), Is.EqualTo(SecurityOperationState.Applied));
        await LockAsync("999");
        Assert.That(await UnlockAsync(operation), Is.EqualTo(SecurityOperationState.Applied));
        var lockValue = await _database.StringGetAsync(LockKey());
        var failureValue = await _database.StringGetAsync(FailureKey());
        Assert.Multiple(() =>
        {
            Assert.That(lockValue.ToString(), Is.EqualTo("999"));
            Assert.That(failureValue.ToString(), Is.EqualTo("3"));
        });
        Assert.That(await ReadUnlockAsync(operation), Is.EqualTo(SecurityOperationState.Applied));
    }

    [Test]
    public async Task Unlock_ConcurrentSameOperation_AllReturnSameReceiptWithoutSecondMutation()
    {
        var operation = Operation(SecurityOperationStep.Unlock);
        await LockAsync();
        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => UnlockAsync(operation)));
        Assert.That(results, Is.All.EqualTo(SecurityOperationState.Applied));
        Assert.That(await _database.KeyExistsAsync(LockKey()), Is.False);
        Assert.That(await _database.KeyExistsAsync(FailureKey()), Is.False);
    }

    [Test]
    public async Task Unlock_DifferentOperationsOnOneLock_OnlyOneIsApplied()
    {
        var first = Operation(SecurityOperationStep.Unlock);
        var second = Operation(SecurityOperationStep.Unlock);
        await LockAsync();
        var results = await Task.WhenAll(UnlockAsync(first), UnlockAsync(second));
        Assert.That(results.Count(s => s == SecurityOperationState.Applied), Is.EqualTo(1));
        Assert.That(results.Count(s => s == SecurityOperationState.NoChange), Is.EqualTo(1));
    }

    [Test]
    public async Task Unlock_AbsentLock_LeavesFailureCounterAndReplaysNoChangeAfterNewLock()
    {
        var operation = Operation(SecurityOperationStep.Unlock);
        await _database.StringSetAsync(FailureKey(), "3", _ttl);
        Assert.That(await UnlockAsync(operation), Is.EqualTo(SecurityOperationState.NoChange));
        Assert.That((await _database.StringGetAsync(FailureKey())).ToString(), Is.EqualTo("3"));
        await LockAsync();
        Assert.That(await UnlockAsync(operation), Is.EqualTo(SecurityOperationState.NoChange));
        Assert.That(await _database.KeyExistsAsync(LockKey()), Is.True);
    }

    [Test]
    public async Task Reset_AbsentLockWithFailureCounter_ClearsCounterAndRecordsApplied()
    {
        var operation = Operation(SecurityOperationStep.Unlock);
        await _database.StringSetAsync(FailureKey(), "3", _ttl);
        Assert.That(await UnlockAsync(operation, true), Is.EqualTo(SecurityOperationState.Applied));
        Assert.That(await _database.KeyExistsAsync(FailureKey()), Is.False);
        Assert.That(await ReadUnlockAsync(operation, true), Is.EqualTo(SecurityOperationState.Applied));
    }

    [Test]
    public async Task Reset_NoLockOrFailures_RecordsNoChange()
    {
        var operation = Operation(SecurityOperationStep.Unlock);
        Assert.That(await UnlockAsync(operation, true), Is.EqualTo(SecurityOperationState.NoChange));
    }

    [Test]
    public async Task Revoke_ReplayUsesOriginalCutoffAndDoesNotRevokeNewSessions()
    {
        var operation = Operation(SecurityOperationStep.Revocation);
        var cutoff = _now.AddMinutes(-5);
        Assert.That(await RevokeAsync(operation, cutoff), Is.EqualTo(SecurityOperationState.Applied));
        Assert.That(await RevokeAsync(operation, cutoff), Is.EqualTo(SecurityOperationState.Applied));
        var persisted = long.Parse((await _database.StringGetAsync(RevocationKey())).ToString(), CultureInfo.InvariantCulture);
        Assert.That(persisted, Is.EqualTo(cutoff.ToUnixTimeMilliseconds()));
        Assert.That(_now.AddMinutes(-1).ToUnixTimeMilliseconds(), Is.GreaterThan(persisted));
        Assert.That(await ReadRevocationAsync(operation, cutoff), Is.EqualTo(SecurityOperationState.Applied));
        var ttl = await _database.KeyTimeToLiveAsync(RevocationKey());
        Assert.That(ttl, Is.GreaterThan(TimeSpan.FromDays(6)).And.LessThanOrEqualTo(TimeSpan.FromDays(7)));
    }

    [Test]
    public async Task Revoke_OlderOperationDoesNotLowerOrRefreshNewerCutoff()
    {
        var operation = Operation(SecurityOperationStep.Revocation);
        await _database.StringSetAsync(RevocationKey(), _now.AddMinutes(-1).ToUnixTimeMilliseconds(), _ttl);
        Assert.That(await RevokeAsync(operation, _now.AddMinutes(-2)), Is.EqualTo(SecurityOperationState.NoChange));
        Assert.That((await _database.StringGetAsync(RevocationKey())).ToString(),
            Is.EqualTo(_now.AddMinutes(-1).ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture)));
        Assert.That(await _database.KeyTimeToLiveAsync(RevocationKey()), Is.LessThanOrEqualTo(_ttl));
    }

    [Test]
    public async Task Revoke_ReceiptReplayDoesNotOverwriteLaterRevocation()
    {
        var operation = Operation(SecurityOperationStep.Revocation);
        await RevokeAsync(operation, _now.AddMinutes(-5));
        var newer = _now.AddMinutes(-1).ToUnixTimeMilliseconds();
        await _database.StringSetAsync(RevocationKey(), newer, _ttl);
        Assert.That(await RevokeAsync(operation, _now.AddMinutes(-5)), Is.EqualTo(SecurityOperationState.Applied));
        Assert.That((await _database.StringGetAsync(RevocationKey())).ToString(), Is.EqualTo(newer.ToString(CultureInfo.InvariantCulture)));
    }

    [Test]
    public async Task Read_MissingReceipt_ReturnsNullWithoutMutatingLock()
    {
        var operation = Operation(SecurityOperationStep.Unlock);
        await LockAsync();
        Assert.That(await ReadAsync(operation, SecurityOperationStep.Unlock), Is.Null);
        Assert.That(await ReadUnlockAsync(operation), Is.Null);
        Assert.That(await _database.KeyExistsAsync(LockKey()), Is.True);
    }

    [Test]
    public async Task Read_BoundUnlockMismatch_FailsClosedWithoutDeletingRelock()
    {
        var operation = Operation(SecurityOperationStep.Unlock);
        await LockAsync();
        await UnlockAsync(operation);
        await LockAsync();
        Assert.That(async () => await ReadUnlockAsync(operation, true), Throws.TypeOf<InvalidOperationException>());
        Assert.That(async () => await CallAsync<SecurityOperationState?>("ReadUnlockAsync", operation, _target,
            "different_username", false, CancellationToken.None), Throws.TypeOf<InvalidOperationException>());
        Assert.That(await _database.KeyExistsAsync(LockKey()), Is.True);
    }

    [Test]
    public async Task Read_BoundRevocationMismatch_FailsClosedIncludingSubMillisecondDifference()
    {
        var operation = Operation(SecurityOperationStep.Revocation);
        var cutoff = _now.AddMinutes(-5);
        await RevokeAsync(operation, cutoff);
        Assert.That(async () => await ReadRevocationAsync(operation, cutoff.AddTicks(1)), Throws.TypeOf<InvalidOperationException>());
        Assert.That(async () => await RevokeAsync(operation, cutoff.AddTicks(1)), Throws.TypeOf<RedisServerException>());
    }

    [Test]
    public async Task Unlock_ChangedInputForSameOperation_FailsClosed()
    {
        var operation = Operation(SecurityOperationStep.Unlock);
        await UnlockAsync(operation);
        await LockAsync();
        Assert.That(async () => await UnlockAsync(operation, true), Throws.TypeOf<RedisServerException>());
        Assert.That(await _database.KeyExistsAsync(LockKey()), Is.True);
    }

    [TestCase("garbage")]
    [TestCase("1|wrong|wrong|Unlock|bad|Applied")]
    public async Task Receipt_CorruptString_FailsClosed(string corrupt)
    {
        var operation = Operation(SecurityOperationStep.Unlock);
        await _database.StringSetAsync(ReceiptKey(operation, SecurityOperationStep.Unlock), corrupt, _ttl);
        await LockAsync();
        Assert.That(async () => await UnlockAsync(operation), Throws.TypeOf<RedisServerException>());
        Assert.That(async () => await ReadAsync(operation, SecurityOperationStep.Unlock), Throws.TypeOf<InvalidOperationException>());
        Assert.That(await _database.KeyExistsAsync(LockKey()), Is.True);
    }

    [Test]
    public async Task Receipt_WrongRedisType_FailsClosed()
    {
        var operation = Operation(SecurityOperationStep.Unlock);
        await _database.ListRightPushAsync(ReceiptKey(operation, SecurityOperationStep.Unlock), "invalid");
        await LockAsync();
        Assert.That(async () => await UnlockAsync(operation), Throws.TypeOf<RedisServerException>());
        Assert.That(async () => await ReadUnlockAsync(operation), Throws.TypeOf<RedisServerException>());
        Assert.That(await _database.KeyExistsAsync(LockKey()), Is.True);
    }

    [Test]
    public async Task Unlock_InvalidStateType_IsRejectedBeforeDeletingAnyKeys()
    {
        var operation = Operation(SecurityOperationStep.Unlock);
        await LockAsync();
        await _database.KeyDeleteAsync(FailureKey());
        await _database.ListRightPushAsync(FailureKey(), "invalid");
        Assert.That(async () => await UnlockAsync(operation), Throws.TypeOf<RedisServerException>());
        Assert.That(await _database.KeyExistsAsync(LockKey()), Is.True);
        Assert.That(await _database.KeyExistsAsync(ReceiptKey(operation, SecurityOperationStep.Unlock)), Is.False);
    }

    [Test]
    public async Task Revoke_InvalidStateValue_IsRejectedBeforeMutation()
    {
        var operation = Operation(SecurityOperationStep.Revocation);
        await _database.StringSetAsync(RevocationKey(), "invalid", _ttl);
        Assert.That(async () => await RevokeAsync(operation, _now), Throws.TypeOf<RedisServerException>());
        Assert.That((await _database.StringGetAsync(RevocationKey())).ToString(), Is.EqualTo("invalid"));
        Assert.That(await ReadAsync(operation, SecurityOperationStep.Revocation), Is.Null);
    }

    [Test]
    public async Task Receipt_HasBoundedExpiryAndReplayDoesNotExtendIt()
    {
        var operation = Operation(SecurityOperationStep.Unlock);
        await UnlockAsync(operation);
        var key = ReceiptKey(operation, SecurityOperationStep.Unlock);
        var originalTtl = await _database.KeyTimeToLiveAsync(key);
        Assert.That(originalTtl, Is.GreaterThan(TimeSpan.Zero).And.LessThanOrEqualTo(_ttl));
        await UnlockAsync(operation);
        Assert.That(await _database.KeyTimeToLiveAsync(key), Is.LessThanOrEqualTo(originalTtl));
        var receipt = (await _database.StringGetAsync(key)).ToString();
        Assert.That(receipt, Does.Not.Contain(_username));
        Assert.That(await _database.KeyExpireAsync(key, TimeSpan.FromMilliseconds(1)), Is.True);
        await Task.Delay(TimeSpan.FromMilliseconds(30));
        Assert.That(await ReadUnlockAsync(operation), Is.Null);
    }

    [Test]
    public async Task Receipt_WithoutExpiry_IsRejected()
    {
        var operation = Operation(SecurityOperationStep.Unlock);
        await UnlockAsync(operation);
        await _database.KeyExpireAsync(ReceiptKey(operation, SecurityOperationStep.Unlock), (TimeSpan?)null);
        Assert.That(async () => await ReadUnlockAsync(operation), Throws.TypeOf<RedisServerException>());
        Assert.That(async () => await UnlockAsync(operation), Throws.TypeOf<RedisServerException>());
    }

    [Test]
    public async Task Unlock_InvalidTtlOrCancelledBeforeDispatch_LeavesLockIntact()
    {
        var operation = Operation(SecurityOperationStep.Unlock);
        await LockAsync();
        Assert.That(async () => await CallAsync<SecurityOperationState>("UnlockAsync", operation, _target, _username,
            false, TimeSpan.Zero, CancellationToken.None), Throws.TypeOf<ArgumentOutOfRangeException>());
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        Assert.That(async () => await CallAsync<SecurityOperationState>("UnlockAsync", operation, _target, _username,
            false, _ttl, cancellation.Token), Throws.InstanceOf<OperationCanceledException>());
        Assert.That(await _database.KeyExistsAsync(LockKey()), Is.True);
        Assert.That(await ReadUnlockAsync(operation), Is.Null);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Unlock_DelayedFirstMutation_PreservesNewGenerationEvenWithIdenticalValues(bool resetMode)
    {
        var operation = Operation(SecurityOperationStep.Unlock);
        var loginType = typeof(RedisOptions).Assembly.GetType("HQSCare.Infrastructure.Security.RedisLoginAttemptService", true)!;
        var login = (HQSCare.Application.Common.Interfaces.ILoginAttemptService)Activator.CreateInstance(loginType, _connection,
            Options.Create(new RedisOptions { KeyPrefix = _prefix }),
            Options.Create(new LockoutOptions { MaxFailedAttempts = 2, FailureWindowMinutes = 10, LockoutMinutes = 15 }),
            new FakeTimeProvider(_now))!;
        await login.RecordFailureAsync(_username, CancellationToken.None);
        await login.RecordFailureAsync(_username, CancellationToken.None);
        RedisKey[] keys = [ReceiptKey(operation, SecurityOperationStep.Unlock), FailureKey(), LockKey(), GenerationKey()];
        var hash = UsernameHash();
        var mode = resetMode ? "1" : "0";
        var prefix = $"1|{operation:D}|{_target:D}|Unlock|{hash}:{mode}|";
        var snapshotScript = (string)_adapter.GetType().GetField("_snapshotUnlockLua", BindingFlags.Static | BindingFlags.NonPublic)!.GetRawConstantValue()!;
        var mutationScript = (string)_adapter.GetType().GetField("_unlockLua", BindingFlags.Static | BindingFlags.NonPublic)!.GetRawConstantValue()!;
        var snapshot = (RedisResult[])(await _database.ScriptEvaluateAsync(snapshotScript, keys, [prefix]))!;
        // Force the exact late-first-dispatch ordering without pausing or altering the shared Redis server.
        Assert.That(await login.TryUnlockAsync(_username, CancellationToken.None), Is.True);
        await login.RecordFailureAsync(_username, CancellationToken.None);
        await login.RecordFailureAsync(_username, CancellationToken.None);
        var newGeneration = await _database.StringGetAsync(GenerationKey());
        Assert.That(newGeneration.ToString(), Is.Not.EqualTo(snapshot[1].ToString()));
        Assert.That((await _database.StringGetAsync(FailureKey())).ToString(), Is.EqualTo(snapshot[2].ToString()));
        Assert.That((await _database.StringGetAsync(LockKey())).ToString(), Is.EqualTo(snapshot[3].ToString()));
        var result = await _database.ScriptEvaluateAsync(mutationScript, keys,
            [prefix, (long)_ttl.TotalMilliseconds, mode, snapshot[1].ToString(), snapshot[2].ToString(), snapshot[3].ToString(), "dispatch-generation"]);

        Assert.That(result.ToString(), Is.EqualTo(prefix + "NoChange"));
        Assert.That((await _database.StringGetAsync(LockKey())).ToString(), Is.EqualTo(snapshot[3].ToString()));
        Assert.That((await _database.StringGetAsync(FailureKey())).ToString(), Is.EqualTo(snapshot[2].ToString()));
        Assert.That((await _database.StringGetAsync(GenerationKey())).ToString(), Is.EqualTo(newGeneration.ToString()));
        Assert.That(await UnlockAsync(operation, resetMode), Is.EqualTo(SecurityOperationState.NoChange));
        Assert.That(await _database.KeyExistsAsync(LockKey()), Is.True);
    }

    [Test]
    public async Task LoginStateWriters_AdvanceGenerationAtomicallyWithEachMutation()
    {
        var type = typeof(RedisOptions).Assembly.GetType("HQSCare.Infrastructure.Security.RedisLoginAttemptService", true)!;
        var login = (HQSCare.Application.Common.Interfaces.ILoginAttemptService)Activator.CreateInstance(type, _connection,
            Options.Create(new RedisOptions { KeyPrefix = _prefix }),
            Options.Create(new LockoutOptions { MaxFailedAttempts = 2, FailureWindowMinutes = 10, LockoutMinutes = 15 }),
            new FakeTimeProvider(_now))!;
        GenerationKey();
        FailureKey();
        LockKey();
        await login.RecordFailureAsync(_username, CancellationToken.None);
        var first = await _database.StringGetAsync(GenerationKey());
        await login.ResetAsync(_username, CancellationToken.None);
        var reset = await _database.StringGetAsync(GenerationKey());
        await login.RecordFailureAsync(_username, CancellationToken.None);
        var failure = await _database.StringGetAsync(GenerationKey());
        await login.RecordFailureAsync(_username, CancellationToken.None);
        var locked = await _database.StringGetAsync(GenerationKey());
        Assert.That(await login.TryUnlockAsync(_username, CancellationToken.None), Is.True);
        var unlocked = await _database.StringGetAsync(GenerationKey());
        Assert.That(new[] { first.ToString(), reset.ToString(), failure.ToString(), locked.ToString(), unlocked.ToString() },
            Is.Unique.And.All.Matches<string>(value => value.Length == 32));
        Assert.That(await _database.KeyTimeToLiveAsync(GenerationKey()), Is.GreaterThan(TimeSpan.Zero).And.LessThanOrEqualTo(TimeSpan.FromMinutes(15)));
    }

    private Task<T> CallAsync<T>(string method, params object[] arguments) =>
        (Task<T>)_adapter.GetType().GetMethod(method, BindingFlags.Public | BindingFlags.Instance)!.Invoke(_adapter, arguments)!;

    private Task<SecurityOperationState> UnlockAsync(Guid operation, bool resetMode = false) =>
        CallAsync<SecurityOperationState>("UnlockAsync", operation, _target, _username, resetMode, _ttl, CancellationToken.None);

    private Task<SecurityOperationState> RevokeAsync(Guid operation, DateTimeOffset cutoff) =>
        CallAsync<SecurityOperationState>("RevokeAsync", operation, _target, cutoff, _ttl, CancellationToken.None);

    private Task<SecurityOperationState?> ReadAsync(Guid operation, SecurityOperationStep step) =>
        CallAsync<SecurityOperationState?>("ReadAsync", operation, _target, step, CancellationToken.None);

    private Task<SecurityOperationState?> ReadUnlockAsync(Guid operation, bool resetMode = false) =>
        CallAsync<SecurityOperationState?>("ReadUnlockAsync", operation, _target, _username, resetMode, CancellationToken.None);

    private Task<SecurityOperationState?> ReadRevocationAsync(Guid operation, DateTimeOffset cutoff) =>
        CallAsync<SecurityOperationState?>("ReadRevocationAsync", operation, _target, cutoff, CancellationToken.None);

    private Guid Operation(SecurityOperationStep step)
    {
        var operation = Guid.NewGuid();
        ReceiptKey(operation, step);
        return operation;
    }

    private RedisKey ReceiptKey(Guid operation, SecurityOperationStep step) =>
        Track($"{_prefix}:auth:security-operation:{_target:D}:{operation:D}:{step}");

    private RedisKey LockKey() => Track($"{_prefix}:auth:lockout:{UsernameHash()}");
    private RedisKey FailureKey() => Track($"{_prefix}:auth:login-fail:{UsernameHash()}");
    private RedisKey GenerationKey() => Track($"{_prefix}:auth:login-generation:{UsernameHash()}");
    private RedisKey RevocationKey() => Track($"{_prefix}:auth:refresh-revoked-before:{_target:D}");
    private string UsernameHash() => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(HQSCare.Domain.Entities.User.NormalizeUsername(_username))));

    private RedisKey Track(string key)
    {
        var redisKey = (RedisKey)key;
        if (!_keys.Contains(redisKey))
        {
            _keys.Add(redisKey);
        }

        return redisKey;
    }

    private async Task LockAsync(string value = "123")
    {
        await _database.StringSetAsync(LockKey(), value, _ttl);
        await _database.StringSetAsync(FailureKey(), "3", _ttl);
    }
}
