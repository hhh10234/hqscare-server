using System.Data.Common;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using StackExchange.Redis;

namespace HQSCare.Api.IntegrationTests.Security;

[TestFixture]
[NonParallelizable]
public sealed class SecurityOperationStoreTests
{
    private ServiceProvider _services = null!;
    private Guid _actor;
    private Guid _target;
    private FakeTimeProvider _clock = null!;
    private string _prefix = null!;
    private List<RedisKey> _keys = null!;
    private OutcomeCommitFault _commitFault = null!;

    [SetUp]
    public async Task SetUpAsync()
    {
        _clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 9, 10, 0, 0, TimeSpan.Zero));
        _prefix = $"hqscare:test:reconciliation:{Guid.NewGuid():N}";
        _keys = [];
        _commitFault = new OutcomeCommitFault();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:DefaultConnection"] = CustomWebApplicationFactory.GetIntegrationConnectionString(),
            ["ConnectionStrings:Redis"] = CustomWebApplicationFactory.GetIntegrationRedisEndpoint(),
            ["Redis:KeyPrefix"] = _prefix
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddApplication();
        services.AddInfrastructure(configuration);
        services.AddSingleton<IInterceptor>(_commitFault);
        services.RemoveAll<TimeProvider>();
        services.AddSingleton<TimeProvider>(_clock);
        services.RemoveAll<ICurrentUser>();
        var actor = User.Create($"audit_admin_{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.test", "test-hash", "Audit Administrator", role: Roles.CooperativeRepresentative);
        var target = User.Create($"audit_owner_{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.test", "test-hash", "Audit Owner");
        _actor = actor.Id;
        _target = target.Id;
        var usernameHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(User.NormalizeUsername(target.Username))));
        _keys.Add($"{_prefix}:auth:login-generation:{usernameHash}");
        services.AddSingleton<ICurrentUser>(new TestActor(_actor));
        _services = services.BuildServiceProvider();
        await using var scope = _services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await context.Users.AddRangeAsync([actor, target], CancellationToken.None);
        await context.SaveChangesAsync(CancellationToken.None);
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        try
        {
            if (_keys.Count > 0)
            {
                await _services.GetRequiredService<IConnectionMultiplexer>().GetDatabase().KeyDeleteAsync(_keys.ToArray());
            }
        }
        finally
        {
            await _services.DisposeAsync();
        }
    }

    [Test]
    public async Task Intent_CommitsIndependentlyOfUnsavedRequestChanges()
    {
        await using var scope = _services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unsaved = User.Create($"unsaved_{Guid.NewGuid():N}", $"{Guid.NewGuid():N}@example.test", "test-hash", "Unsaved User");
        context.Users.Add(unsaved);
        var result = await scope.ServiceProvider.GetRequiredService<ISecurityOperationStore>().RecordIntentAsync(
            Guid.NewGuid(), _target, SecurityOperationType.Unlock, new string('a', 64), "Unlock requested", CancellationToken.None);
        await using var readScope = _services.CreateAsyncScope();
        var persisted = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Multiple(() =>
        {
            Assert.That(result.Created, Is.True);
            Assert.That(result.Operation.ActorId, Is.EqualTo(_actor));
        });
        Assert.That(await persisted.Users.AnyAsync(u => u.Id == unsaved.Id), Is.False);
        Assert.That(await persisted.SecurityOperationEvents.CountAsync(e => e.OperationId == result.Operation.Id), Is.EqualTo(1));
        Assert.That(await persisted.ChangeHistories.AnyAsync(h => h.SecurityOperationId == result.Operation.Id), Is.False);
    }

    [Test]
    public async Task SameKey_ConcurrentIntents_CommitOneOperationAndOneIntentEvent()
    {
        var id = Guid.NewGuid();
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => RecordAsync(id)));
        Assert.That(results.Count(r => r.Created), Is.EqualTo(1));
        await using var scope = _services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await context.SecurityOperations.CountAsync(o => o.Id == id), Is.EqualTo(1));
        Assert.That(await context.SecurityOperationEvents.CountAsync(e => e.OperationId == id), Is.EqualTo(1));
    }

    [Test]
    public async Task ClaimAndOutcome_ConcurrentWriters_ProduceOneDispatchAndOneHistory()
    {
        var intent = await RecordAsync(Guid.NewGuid());
        var claims = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            await using var scope = _services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ISecurityOperationStore>().TryClaimAsync(
                intent.Operation.Id, SecurityOperationStep.Unlock, intent.Operation.RowVersion, CancellationToken.None);
        }));
        Assert.That(claims.Count(c => c), Is.EqualTo(1));
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            await using var scope = _services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ISecurityOperationStore>().RecordOutcomeAsync(
                intent.Operation.Id, SecurityOperationStep.Unlock, SecurityOperationState.Applied, CancellationToken.None);
        }));
        Assert.That(outcomes, Is.All.True);
        await using var readScope = _services.CreateAsyncScope();
        var context = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await context.SecurityOperationEvents.CountAsync(e => e.OperationId == intent.Operation.Id), Is.EqualTo(3));
        Assert.That(await context.ChangeHistories.CountAsync(h => h.SecurityOperationId == intent.Operation.Id), Is.EqualTo(1));
    }

    [Test]
    public async Task Unknown_CannotRedispatch_ButLaterReceiptCanCompleteOnce()
    {
        var intent = await RecordAsync(Guid.NewGuid());
        await using var scope = _services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ISecurityOperationStore>();
        Assert.That(await store.TryClaimAsync(intent.Operation.Id, SecurityOperationStep.Unlock, intent.Operation.RowVersion, CancellationToken.None), Is.True);
        Assert.That(await store.RecordOutcomeAsync(intent.Operation.Id, SecurityOperationStep.Unlock, SecurityOperationState.Unknown, CancellationToken.None), Is.True);
        var unknown = await store.FindAsync(intent.Operation.Id, CancellationToken.None);
        Assert.That(await store.TryClaimAsync(intent.Operation.Id, SecurityOperationStep.Unlock, unknown!.RowVersion, CancellationToken.None), Is.False);
        Assert.That(await store.RecordOutcomeAsync(intent.Operation.Id, SecurityOperationStep.Unlock, SecurityOperationState.Applied, CancellationToken.None), Is.True);
        Assert.That(await store.RecordOutcomeAsync(intent.Operation.Id, SecurityOperationStep.Unlock, SecurityOperationState.NoChange, CancellationToken.None), Is.False);
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await context.ChangeHistories.CountAsync(h => h.SecurityOperationId == intent.Operation.Id), Is.EqualTo(1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Reconciliation_ReceiptAfterSqlOutcomeLoss_CompletesOnceAndPreservesRelock(bool initiallyUnknown)
    {
        var intent = await RecordAsync(Guid.NewGuid());
        await using var scope = _services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ISecurityOperationStore>();
        Assert.That(await store.TryClaimAsync(intent.Operation.Id, SecurityOperationStep.Unlock, intent.Operation.RowVersion, CancellationToken.None), Is.True);
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var username = await context.Users.Where(u => u.Id == _target).Select(u => u.Username).SingleAsync();
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(username)));
        RedisKey lockKey = $"{_prefix}:auth:lockout:{hash}";
        RedisKey failureKey = $"{_prefix}:auth:login-fail:{hash}";
        RedisKey receiptKey = $"{_prefix}:auth:security-operation:{_target:D}:{intent.Operation.Id:D}:Unlock";
        _keys.AddRange([lockKey, failureKey, receiptKey]);
        var database = _services.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        await database.StringSetAsync(lockKey, "1", TimeSpan.FromMinutes(2));
        var adapterType = typeof(SecurityOperationOptions).Assembly.GetType("HQSCare.Infrastructure.Security.RedisSecurityOperationReceipts", true)!;
        var adapter = scope.ServiceProvider.GetRequiredService(adapterType);
        if (initiallyUnknown)
        {
            Assert.That(await store.RecordOutcomeAsync(intent.Operation.Id, SecurityOperationStep.Unlock, SecurityOperationState.Unknown, CancellationToken.None), Is.True);
        }

        var mutation = (Task<SecurityOperationState>)adapterType.GetMethod("UnlockAsync")!.Invoke(adapter,
            [intent.Operation.Id, _target, username, false, TimeSpan.FromDays(7), CancellationToken.None])!;
        Assert.That(await mutation, Is.EqualTo(SecurityOperationState.Applied));
        await database.StringSetAsync(lockKey, "999", TimeSpan.FromMinutes(2));
        _clock.Advance(TimeSpan.FromSeconds(11));
        await ReconcileAsync(scope.ServiceProvider);
        await ReconcileAsync(scope.ServiceProvider);
        Assert.That((await database.StringGetAsync(lockKey)).ToString(), Is.EqualTo("999"));
        Assert.That((await store.FindAsync(intent.Operation.Id, CancellationToken.None))!.UnlockState, Is.EqualTo(SecurityOperationState.Applied));
        Assert.That(await context.ChangeHistories.CountAsync(h => h.SecurityOperationId == intent.Operation.Id), Is.EqualTo(1));
    }

    [Test]
    public async Task Reconciliation_MissingReceipt_AfterDeadlineIsUnknownAndNeverUnlocks()
    {
        var intent = await RecordAsync(Guid.NewGuid());
        await using var scope = _services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ISecurityOperationStore>();
        Assert.That(await store.TryClaimAsync(intent.Operation.Id, SecurityOperationStep.Unlock, intent.Operation.RowVersion, CancellationToken.None), Is.True);
        await ReconcileAsync(scope.ServiceProvider);
        Assert.That((await store.FindAsync(intent.Operation.Id, CancellationToken.None))!.UnlockState, Is.EqualTo(SecurityOperationState.DispatchStarted));
        _clock.Advance(TimeSpan.FromSeconds(11));
        await ReconcileAsync(scope.ServiceProvider);
        await ReconcileAsync(scope.ServiceProvider);
        Assert.That((await store.FindAsync(intent.Operation.Id, CancellationToken.None))!.UnlockState, Is.EqualTo(SecurityOperationState.Unknown));
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await context.ChangeHistories.AnyAsync(h => h.SecurityOperationId == intent.Operation.Id), Is.False);
        Assert.That(await context.SecurityOperationEvents.CountAsync(e => e.OperationId == intent.Operation.Id && e.State == SecurityOperationState.Unknown), Is.EqualTo(1));
    }

    [Test]
    public async Task Reconciliation_UnknownBacklog_PagingAdvancesPastOldOperations()
    {
        await using var scope = _services.CreateAsyncScope();
        var settings = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<SecurityOperationOptions>>().Value;
        settings.BatchSize = 1;
        var first = await RecordAsync(Guid.NewGuid());
        var second = await RecordAsync(Guid.NewGuid());
        var store = scope.ServiceProvider.GetRequiredService<ISecurityOperationStore>();
        foreach (var intent in new[] { first, second })
        {
            Assert.That(await store.TryClaimAsync(intent.Operation.Id, SecurityOperationStep.Unlock, intent.Operation.RowVersion, CancellationToken.None), Is.True);
        }
        _clock.Advance(TimeSpan.FromSeconds(11));
        Guid? cursor = null;
        var visited = new HashSet<Guid>();
        do
        {
            cursor = await ReconcileAsync(scope.ServiceProvider, cursor);
            if (cursor.HasValue)
            {
                Assert.That(visited.Add(cursor.Value), Is.True, "A page cursor must not repeat.");
            }
        } while (cursor.HasValue);

        Assert.That(visited, Does.Contain(first.Operation.Id).And.Contain(second.Operation.Id));
        Assert.That((await store.FindAsync(first.Operation.Id, CancellationToken.None))!.UnlockState, Is.EqualTo(SecurityOperationState.Unknown));
        Assert.That((await store.FindAsync(second.Operation.Id, CancellationToken.None))!.UnlockState, Is.EqualTo(SecurityOperationState.Unknown));
    }

    [TestCase(SecurityOperationType.Unlock, false)]
    [TestCase(SecurityOperationType.ResetAccess, false)]
    [TestCase(SecurityOperationType.ResetAccess, true)]
    [TestCase(SecurityOperationType.Deactivate, false)]
    [TestCase(SecurityOperationType.Deactivate, true)]
    public async Task Reconciliation_OutcomeCommitFailure_RollsBackAuditThenRecoversReceipt(
        SecurityOperationType operationType, bool newerRevocationExists)
    {
        await using var scope = _services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ISecurityOperationStore>();
        var intent = await store.RecordIntentAsync(Guid.NewGuid(), _target, operationType,
            new string('b', 64), "Security operation commit fault test", CancellationToken.None);
        var step = operationType == SecurityOperationType.Unlock
            ? SecurityOperationStep.Unlock : SecurityOperationStep.Revocation;
        Assert.That(await store.TryClaimAsync(intent.Operation.Id, step, intent.Operation.RowVersion, CancellationToken.None), Is.True);
        var database = _services.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        RedisKey receiptKey = $"{_prefix}:auth:security-operation:{_target:D}:{intent.Operation.Id:D}:{step}";
        _keys.Add(receiptKey);
        var adapterType = typeof(SecurityOperationOptions).Assembly.GetType("HQSCare.Infrastructure.Security.RedisSecurityOperationReceipts", true)!;
        var adapter = scope.ServiceProvider.GetRequiredService(adapterType);
        RedisKey stateKey;
        Task<SecurityOperationState> mutation;
        if (step == SecurityOperationStep.Unlock)
        {
            var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var username = await context.Users.Where(u => u.Id == _target).Select(u => u.Username).SingleAsync();
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(username)));
            stateKey = $"{_prefix}:auth:lockout:{hash}";
            _keys.AddRange([stateKey, $"{_prefix}:auth:login-fail:{hash}"]);
            await database.StringSetAsync(stateKey, "1", TimeSpan.FromMinutes(2));
            mutation = (Task<SecurityOperationState>)adapterType.GetMethod("UnlockAsync")!.Invoke(adapter,
                [intent.Operation.Id, _target, username, false, TimeSpan.FromDays(7), CancellationToken.None])!;
        }
        else
        {
            stateKey = $"{_prefix}:auth:refresh-revoked-before:{_target:D}";
            _keys.Add(stateKey);
            if (newerRevocationExists)
            {
                await database.StringSetAsync(stateKey, intent.Operation.RevocationCutoff.AddMinutes(1).ToUnixTimeMilliseconds(), TimeSpan.FromDays(7));
            }

            mutation = (Task<SecurityOperationState>)adapterType.GetMethod("RevokeAsync")!.Invoke(adapter,
                [intent.Operation.Id, _target, intent.Operation.RevocationCutoff, TimeSpan.FromDays(7), CancellationToken.None])!;
        }

        var expectedOutcome = newerRevocationExists ? SecurityOperationState.NoChange : SecurityOperationState.Applied;
        Assert.That(await mutation, Is.EqualTo(expectedOutcome));
        Assert.That(await database.KeyExistsAsync(receiptKey), Is.True);
        _commitFault.Arm();
        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await store.RecordOutcomeAsync(intent.Operation.Id, step, expectedOutcome, CancellationToken.None));
        Assert.That(_commitFault.Failures, Is.EqualTo(1));
        var persisted = await store.FindAsync(intent.Operation.Id, CancellationToken.None);
        Assert.That(step == SecurityOperationStep.Unlock ? persisted!.UnlockState : persisted!.RevocationState,
            Is.EqualTo(SecurityOperationState.DispatchStarted));
        await using var readScope = _services.CreateAsyncScope();
        var read = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await read.ChangeHistories.AnyAsync(h => h.SecurityOperationId == intent.Operation.Id), Is.False);
        Assert.That(await read.SecurityOperationEvents.CountAsync(e => e.OperationId == intent.Operation.Id), Is.EqualTo(2));

        // Reconciliation must not repeat the old mutation against a later lock or revocation cutoff.
        var laterValue = step == SecurityOperationStep.Unlock ? "999"
            : intent.Operation.RevocationCutoff.AddMinutes(2).ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
        await database.StringSetAsync(stateKey, laterValue, TimeSpan.FromDays(7));
        _clock.Advance(TimeSpan.FromSeconds(11));
        await ReconcileAsync(scope.ServiceProvider);
        await ReconcileAsync(scope.ServiceProvider);
        var completed = await store.FindAsync(intent.Operation.Id, CancellationToken.None);
        Assert.That(step == SecurityOperationStep.Unlock ? completed!.UnlockState : completed!.RevocationState, Is.EqualTo(expectedOutcome));
        Assert.That(completed!.RevocationCutoff, Is.EqualTo(intent.Operation.RevocationCutoff));
        Assert.That((await database.StringGetAsync(stateKey)).ToString(), Is.EqualTo(laterValue));
        Assert.That(await read.SecurityOperationEvents.CountAsync(e => e.OperationId == intent.Operation.Id), Is.EqualTo(3));
        Assert.That(await read.ChangeHistories.CountAsync(h => h.SecurityOperationId == intent.Operation.Id), Is.EqualTo(newerRevocationExists ? 0 : 1));
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Reconciliation_ResetUnlockReceipt_UsesResetBindingAndPreservesLaterFailures(bool alreadyClear)
    {
        await using var scope = _services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ISecurityOperationStore>();
        var intent = await store.RecordIntentAsync(Guid.NewGuid(), _target, SecurityOperationType.ResetAccess,
            new string('c', 64), "Reset unlock reconciliation test", CancellationToken.None);
        Assert.That(await store.TryClaimAsync(intent.Operation.Id, SecurityOperationStep.Revocation, intent.Operation.RowVersion, CancellationToken.None), Is.True);
        Assert.That(await store.RecordOutcomeAsync(intent.Operation.Id, SecurityOperationStep.Revocation, SecurityOperationState.NoChange, CancellationToken.None), Is.True);
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var operation = await context.SecurityOperations.SingleAsync(o => o.Id == intent.Operation.Id);
        // Only schedules the post-business unlock checkpoint; credential transaction behavior is tested separately.
        context.SecurityOperationEvents.Add(operation.RecordBusinessCommit(_clock.GetUtcNow())!);
        await context.SaveChangesAsync(CancellationToken.None);
        var ready = await store.FindAsync(intent.Operation.Id, CancellationToken.None);
        Assert.That(await store.TryClaimAsync(intent.Operation.Id, SecurityOperationStep.Unlock, ready!.RowVersion, CancellationToken.None), Is.True);
        var username = await context.Users.Where(u => u.Id == _target).Select(u => u.Username).SingleAsync();
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(username)));
        RedisKey failureKey = $"{_prefix}:auth:login-fail:{hash}";
        RedisKey lockKey = $"{_prefix}:auth:lockout:{hash}";
        RedisKey receiptKey = $"{_prefix}:auth:security-operation:{_target:D}:{intent.Operation.Id:D}:Unlock";
        _keys.AddRange([failureKey, lockKey, receiptKey]);
        var database = _services.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        if (!alreadyClear)
        {
            await database.StringSetAsync(failureKey, "2", TimeSpan.FromMinutes(2));
        }

        var adapterType = typeof(SecurityOperationOptions).Assembly.GetType("HQSCare.Infrastructure.Security.RedisSecurityOperationReceipts", true)!;
        var adapter = scope.ServiceProvider.GetRequiredService(adapterType);
        var mutation = (Task<SecurityOperationState>)adapterType.GetMethod("UnlockAsync")!.Invoke(adapter,
            [intent.Operation.Id, _target, username, true, TimeSpan.FromDays(7), CancellationToken.None])!;
        var expected = alreadyClear ? SecurityOperationState.NoChange : SecurityOperationState.Applied;
        Assert.That(await mutation, Is.EqualTo(expected));
        await database.StringSetAsync(failureKey, "3", TimeSpan.FromMinutes(2));
        await database.StringSetAsync(lockKey, "999", TimeSpan.FromMinutes(2));
        _clock.Advance(TimeSpan.FromSeconds(11));
        await ReconcileAsync(scope.ServiceProvider);
        await ReconcileAsync(scope.ServiceProvider);
        Assert.That((await store.FindAsync(intent.Operation.Id, CancellationToken.None))!.UnlockState, Is.EqualTo(expected));
        Assert.That((await database.StringGetAsync(failureKey)).ToString(), Is.EqualTo("3"));
        Assert.That((await database.StringGetAsync(lockKey)).ToString(), Is.EqualTo("999"));
        Assert.That(await context.ChangeHistories.CountAsync(h => h.SecurityOperationId == intent.Operation.Id), Is.EqualTo(alreadyClear ? 0 : 1));
        if (!alreadyClear)
        {
            var history = await context.ChangeHistories.SingleAsync(h => h.SecurityOperationId == intent.Operation.Id);
            Assert.That(history.ChangedFields, Is.EqualTo("LoginAttemptState"));
        }
    }

    [Test]
    public async Task Reconciliation_CancelledBeforeScan_DoesNotChangePendingOperation()
    {
        var intent = await RecordAsync(Guid.NewGuid());
        await using var scope = _services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<ISecurityOperationStore>();
        Assert.That(await store.TryClaimAsync(intent.Operation.Id, SecurityOperationStep.Unlock, intent.Operation.RowVersion, CancellationToken.None), Is.True);
        _clock.Advance(TimeSpan.FromSeconds(11));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var type = typeof(SecurityOperationOptions).Assembly.GetType("HQSCare.Infrastructure.Security.SecurityOperationReconciler", true)!;
        Assert.That(async () => await (Task<Guid?>)type.GetMethod("RunPageAsync")!.Invoke(
            scope.ServiceProvider.GetRequiredService(type), [null, cancellation.Token])!,
            Throws.InstanceOf<OperationCanceledException>());
        Assert.That((await store.FindAsync(intent.Operation.Id, CancellationToken.None))!.UnlockState, Is.EqualTo(SecurityOperationState.DispatchStarted));
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await context.SecurityOperationEvents.CountAsync(e => e.OperationId == intent.Operation.Id), Is.EqualTo(2));
        Assert.That(await context.ChangeHistories.AnyAsync(h => h.SecurityOperationId == intent.Operation.Id), Is.False);
    }

    [Test]
    public async Task Dispatcher_SameOperationConcurrentRequests_OnlyOneDispatches()
    {
        var intent = await RecordAsync(Guid.NewGuid());
        RedisKey receiptKey = $"{_prefix}:auth:security-operation:{_target:D}:{intent.Operation.Id:D}:Unlock";
        _keys.Add(receiptKey);
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            await using var scope = _services.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<ISecurityOperationDispatcher>().DispatchAsync(
                intent.Operation.Id, SecurityOperationStep.Unlock, null, CancellationToken.None);
        }));
        Assert.That(results.Count(r => r.IsSuccess), Is.EqualTo(1));
        Assert.That(results.Single(r => r.IsSuccess).Value, Is.EqualTo(SecurityOperationState.NoChange));
        await using var readScope = _services.CreateAsyncScope();
        var context = readScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.That(await context.SecurityOperationEvents.CountAsync(e => e.OperationId == intent.Operation.Id), Is.EqualTo(3));
        Assert.That(await context.ChangeHistories.AnyAsync(h => h.SecurityOperationId == intent.Operation.Id), Is.False);
        Assert.That(await _services.GetRequiredService<IConnectionMultiplexer>().GetDatabase().KeyExistsAsync(receiptKey), Is.True);
    }

    [TestCase("inactive")]
    [TestCase("role")]
    [TestCase("version")]
    public async Task Dispatcher_TargetRevalidationRejects_WithoutRedisReceipt(string invalidState)
    {
        await using var scope = _services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var target = await context.Users.SingleAsync(u => u.Id == _target);
        var originalVersion = target.RowVersion.ToArray();
        if (invalidState == "inactive")
        {
            target.Deactivate(_clock.GetUtcNow());
            await context.SaveChangesAsync(CancellationToken.None);
            originalVersion = target.RowVersion.ToArray();
        }
        else if (invalidState == "version")
        {
            target.UpdateProfile("Updated Account", null);
            await context.SaveChangesAsync(CancellationToken.None);
        }

        var targetId = invalidState == "role" ? _actor : _target;
        if (invalidState == "role")
        {
            originalVersion = await context.Users.Where(u => u.Id == _actor).Select(u => u.RowVersion).SingleAsync();
        }

        var store = scope.ServiceProvider.GetRequiredService<ISecurityOperationStore>();
        var intent = await store.RecordIntentAsync(Guid.NewGuid(), targetId, SecurityOperationType.Deactivate,
            new string('d', 64), "Target revalidation test", CancellationToken.None);
        RedisKey receiptKey = $"{_prefix}:auth:security-operation:{targetId:D}:{intent.Operation.Id:D}:Revocation";
        _keys.Add(receiptKey);
        var result = await scope.ServiceProvider.GetRequiredService<ISecurityOperationDispatcher>().DispatchAsync(
            intent.Operation.Id, SecurityOperationStep.Revocation, originalVersion, CancellationToken.None);
        Assert.That(result.IsFailure, Is.True);
        var expectedCode = invalidState == "inactive" ? "User.AccountInactive"
            : invalidState == "role" ? "User.CannotModifyNonOrchardOwner" : "Common.ConcurrencyConflict";
        Assert.That(result.Error.Code, Is.EqualTo(expectedCode));
        Assert.That((await store.FindAsync(intent.Operation.Id, CancellationToken.None))!.RevocationState, Is.EqualTo(SecurityOperationState.Rejected));
        Assert.That(await _services.GetRequiredService<IConnectionMultiplexer>().GetDatabase().KeyExistsAsync(receiptKey), Is.False);
        Assert.That(await context.ChangeHistories.AnyAsync(h => h.SecurityOperationId == intent.Operation.Id), Is.False);
    }

    [Test]
    public async Task Dispatcher_TargetLockedByDeactivate_RevalidatesAfterLockRelease()
    {
        var intent = await RecordAsync(Guid.NewGuid());
        await using var blockerScope = _services.CreateAsyncScope();
        var context = blockerScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync();
        var target = await context.Users.FromSqlInterpolated(
            $"SELECT * FROM [Users] WITH (UPDLOCK, ROWLOCK) WHERE [Id] = {_target}").SingleAsync();
        await using var dispatchScope = _services.CreateAsyncScope();
        var dispatcher = dispatchScope.ServiceProvider.GetRequiredService<ISecurityOperationDispatcher>();
        var store = dispatchScope.ServiceProvider.GetRequiredService<ISecurityOperationStore>();
        var dispatch = dispatcher.DispatchAsync(intent.Operation.Id, SecurityOperationStep.Unlock, null, CancellationToken.None);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(4));
        while ((await store.FindAsync(intent.Operation.Id, deadline.Token))!.UnlockState != SecurityOperationState.DispatchStarted)
        {
            await Task.Delay(10, deadline.Token);
        }

        Assert.That(dispatch.IsCompleted, Is.False, "Dispatch must wait for the target row lock.");
        target.Deactivate(_clock.GetUtcNow());
        await context.SaveChangesAsync(CancellationToken.None);
        await transaction.CommitAsync(CancellationToken.None);
        var result = await dispatch;
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("User.AccountInactive"));
        Assert.That((await store.FindAsync(intent.Operation.Id, CancellationToken.None))!.UnlockState, Is.EqualTo(SecurityOperationState.Rejected));
        RedisKey receiptKey = $"{_prefix}:auth:security-operation:{_target:D}:{intent.Operation.Id:D}:Unlock";
        Assert.That(await _services.GetRequiredService<IConnectionMultiplexer>().GetDatabase().KeyExistsAsync(receiptKey), Is.False);
        Assert.That(await context.ChangeHistories.AnyAsync(h => h.SecurityOperationId == intent.Operation.Id), Is.False);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Dispatcher_ResetPostcommit_UsesBusinessCheckpointAndRevalidatesActiveState(bool deactivateAfterCommit)
    {
        await using var scope = _services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var target = await context.Users.SingleAsync(u => u.Id == _target);
        var clientVersion = target.RowVersion.ToArray();
        var store = scope.ServiceProvider.GetRequiredService<ISecurityOperationStore>();
        var intent = await store.RecordIntentAsync(Guid.NewGuid(), _target, SecurityOperationType.ResetAccess,
            new string('f', 64), "Postcommit phase revalidation", CancellationToken.None);
        Assert.That(await store.TryClaimAsync(intent.Operation.Id, SecurityOperationStep.Revocation,
            intent.Operation.RowVersion, CancellationToken.None), Is.True);
        Assert.That(await store.RecordOutcomeAsync(intent.Operation.Id, SecurityOperationStep.Revocation,
            SecurityOperationState.NoChange, CancellationToken.None), Is.True);
        var operation = await context.SecurityOperations.SingleAsync(o => o.Id == intent.Operation.Id);
        // This creates the committed phase-B checkpoint only; it is not proof of handler/UoW integration.
        target.SetTemporaryPassword("test-password-hash", _clock.GetUtcNow());
        var unlockIntent = operation.RecordBusinessCommit(_clock.GetUtcNow());
        context.SecurityOperationEvents.Add(unlockIntent!);
        await context.SaveChangesAsync(CancellationToken.None);
        Assert.That(target.RowVersion, Is.Not.EqualTo(clientVersion));
        if (deactivateAfterCommit)
        {
            target.Deactivate(_clock.GetUtcNow());
            await context.SaveChangesAsync(CancellationToken.None);
        }

        RedisKey receiptKey = $"{_prefix}:auth:security-operation:{_target:D}:{intent.Operation.Id:D}:Unlock";
        _keys.Add(receiptKey);
        var result = await scope.ServiceProvider.GetRequiredService<ISecurityOperationDispatcher>().DispatchAsync(
            intent.Operation.Id, SecurityOperationStep.Unlock, clientVersion, CancellationToken.None);
        if (deactivateAfterCommit)
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo("User.AccountInactive"));
            Assert.That(await _services.GetRequiredService<IConnectionMultiplexer>().GetDatabase().KeyExistsAsync(receiptKey), Is.False);
        }
        else
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.EqualTo(SecurityOperationState.NoChange));
            Assert.That(await _services.GetRequiredService<IConnectionMultiplexer>().GetDatabase().KeyExistsAsync(receiptKey), Is.True);
        }
    }

    [Test]
    public async Task Dispatcher_AnotherActorsOperation_IsNotClaimed()
    {
        await using var scope = _services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var operation = SecurityOperation.Create(Guid.NewGuid(), _target, _target, SecurityOperationType.Unlock,
            new string('e', 64), "Different actor binding", _clock.GetUtcNow());
        context.SecurityOperations.Add(operation);
        context.SecurityOperationEvents.Add(SecurityOperationEvent.Create(operation.Id,
            SecurityOperationStep.Unlock, SecurityOperationState.IntentRecorded, _clock.GetUtcNow()));
        await context.SaveChangesAsync(CancellationToken.None);
        var result = await scope.ServiceProvider.GetRequiredService<ISecurityOperationDispatcher>().DispatchAsync(
            operation.Id, SecurityOperationStep.Unlock, null, CancellationToken.None);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("SecurityOperation.BindingConflict"));
        Assert.That(await context.SecurityOperationEvents.CountAsync(e => e.OperationId == operation.Id), Is.EqualTo(1));
    }

    private sealed class OutcomeCommitFault : DbTransactionInterceptor
    {
        private int _armed;
        public int Failures { get; private set; }

        public void Arm() => Interlocked.Exchange(ref _armed, 1);

        public override ValueTask<InterceptionResult> TransactionCommittingAsync(
            DbTransaction transaction, TransactionEventData eventData, InterceptionResult result,
            CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref _armed, 0) == 1)
            {
                Failures++;
                throw new InvalidOperationException("Injected security operation outcome transaction commit failure.");
            }

            return base.TransactionCommittingAsync(transaction, eventData, result, cancellationToken);
        }
    }

    private static async Task<Guid?> ReconcileAsync(IServiceProvider services, Guid? afterId = null)
    {
        var type = typeof(SecurityOperationOptions).Assembly.GetType("HQSCare.Infrastructure.Security.SecurityOperationReconciler", true)!;
        return await (Task<Guid?>)type.GetMethod("RunPageAsync")!.Invoke(services.GetRequiredService(type), [afterId, CancellationToken.None])!;
    }

    private async Task<(bool Created, HQSCare.Application.Common.Security.SecurityOperationSnapshot Operation)> RecordAsync(Guid id)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ISecurityOperationStore>().RecordIntentAsync(
            id, _target, SecurityOperationType.Unlock, new string('a', 64), "Unlock requested", CancellationToken.None);
    }

    private sealed class TestActor(Guid id) : ICurrentUser
    {
        public Guid Id => id;
        public Guid? IdOrNull => id;
        public Guid SessionId => Guid.Empty;
        public bool IsInRole(string role) => role == Roles.CooperativeRepresentative;
    }
}
