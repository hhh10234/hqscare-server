using System.Reflection;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.BackgroundJobs;
using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using StackExchange.Redis;

namespace HQSCare.Infrastructure.UnitTests.BackgroundJobs;

[TestFixture]
public sealed class ReminderScheduleAndFormattingTests
{
    private FakeTimeProvider _timeProvider = null!;

    [SetUp]
    public void SetUp()
    {
        _timeProvider = new FakeTimeProvider(new DateTimeOffset(2026, 11, 25, 0, 0, 0, TimeSpan.Zero));
    }

    // UT-RMJ-001: Daily schedule boundary at 05:00:00 UTC+7 (22:00:00 UTC preceding UTC day)
    [Test]
    public void ResolveEffectiveRunDateAndWakeDelay_Across0500VietnamBoundary_ShiftsAt2200Utc()
    {
        var beforeBoundaryUtc = new DateTimeOffset(2026, 11, 24, 21, 59, 59, TimeSpan.Zero); // 2026-11-25 04:59:59+07:00
        var atBoundaryUtc = new DateTimeOffset(2026, 11, 24, 22, 0, 0, TimeSpan.Zero);      // 2026-11-25 05:00:00+07:00
        var continuationDelay = TimeSpan.FromSeconds(30);

        var runDateBefore = ReminderScheduleHelper.ResolveEffectiveRunDate(beforeBoundaryUtc);
        var wakeBefore = ReminderScheduleHelper.ComputeNextWakeDelay(beforeBoundaryUtc, continuationPending: false);

        var runDateAt = ReminderScheduleHelper.ResolveEffectiveRunDate(atBoundaryUtc);
        var wakeAt = ReminderScheduleHelper.ComputeNextWakeDelay(atBoundaryUtc, continuationPending: false);

        var wakeContinuation = ReminderScheduleHelper.ComputeNextWakeDelay(
            atBoundaryUtc,
            continuationPending: true,
            continuationDelay: continuationDelay);

        Assert.Multiple(() =>
        {
            Assert.That(runDateBefore, Is.EqualTo(new DateOnly(2026, 11, 24)));
            Assert.That(wakeBefore, Is.EqualTo(TimeSpan.FromSeconds(1)));
            Assert.That(runDateAt, Is.EqualTo(new DateOnly(2026, 11, 25)));
            Assert.That(wakeAt, Is.EqualTo(TimeSpan.FromHours(24)));
            Assert.That(wakeContinuation, Is.EqualTo(continuationDelay));
        });
    }

    // UT-RMJ-002: Startup catch-up and pre-05:00 UTC+7 non-premature evaluation
    [Test]
    public async Task CareDueCycleExecutor_AtPre0500AndPost0500VietnamStartup_CatchesUpMissedWithoutEarlyFiring()
    {
        var missedCandidateId = Guid.Parse("00000000-0000-0000-0000-000000000101");
        var tomorrowCandidateId = Guid.Parse("00000000-0000-0000-0000-000000000102");
        var ownerId = Guid.NewGuid();
        var cropSeasonId = Guid.NewGuid();
        var stageId = Guid.NewGuid();
        var careActionId = Guid.NewGuid();

        var store = new InMemoryCareDueStoreForScheduleTest(
        [
            new CareDueReminderCandidate(
                missedCandidateId,
                new DateOnly(2026, 11, 25),
                "Foliar Feeding",
                CareActionRecurrence.OneTime,
                stageId,
                CropSeasonStageStatus.Active,
                cropSeasonId,
                "Winter-Spring 2026",
                CropSeasonStatus.Active,
                "Zone North",
                OrchardStatus.Active,
                ownerId,
                OwnerIsActive: true,
                OwnerIsDeleted: false,
                CareActionId: careActionId,
                LinkedTasks: [],
                Adjustments: []),
            new CareDueReminderCandidate(
                tomorrowCandidateId,
                new DateOnly(2026, 11, 26),
                "Organic Mulching",
                CareActionRecurrence.OneTime,
                stageId,
                CropSeasonStageStatus.Active,
                cropSeasonId,
                "Winter-Spring 2026",
                CropSeasonStatus.Active,
                "Zone North",
                OrchardStatus.Active,
                ownerId,
                OwnerIsActive: true,
                OwnerIsDeleted: false,
                CareActionId: careActionId,
                LinkedTasks: [],
                Adjustments: [])
        ]);

        var scopeFactory = new RecordingServiceScopeFactory(_ => new TestServiceProvider(
            new Dictionary<Type, object> { [typeof(ICareDueReminderStore)] = store }));
        var logger = new RecordingLogger<CareDueReminderCycleExecutor>();
        var options = Microsoft.Extensions.Options.Options.Create(new ReminderJobsOptions());

        // Pre-05:00 startup: 2026-11-25 03:00:00+07:00 (2026-11-24T20:00:00Z) -> effectiveRunDate = 2026-11-24
        _timeProvider = new FakeTimeProvider(new DateTimeOffset(2026, 11, 24, 20, 0, 0, TimeSpan.Zero));
        var executor = new CareDueReminderCycleExecutor(scopeFactory, _timeProvider, options, logger);

        var preResult = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(preResult.CreatedCount, Is.EqualTo(1));
            Assert.That(store.SavedNotifications, Has.Count.EqualTo(1));
            Assert.That(store.SavedNotifications[0].ReferenceRecordId, Is.EqualTo(missedCandidateId));
            Assert.That(
                store.SavedNotifications[0].DeduplicationKey,
                Is.EqualTo(ReminderNotificationFormatter.BuildCareDueDeduplicationKey(missedCandidateId, new DateOnly(2026, 11, 25))));
        });

        // Post-05:00 run: 2026-11-25 08:30:00+07:00 (2026-11-25T01:30:00Z) -> effectiveRunDate = 2026-11-25
        _timeProvider.SetUtcNow(new DateTimeOffset(2026, 11, 25, 1, 30, 0, TimeSpan.Zero));
        var postResult = await executor.ExecuteCycleAsync(Guid.Empty, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(postResult.CreatedCount, Is.EqualTo(1));
            Assert.That(store.SavedNotifications, Has.Count.EqualTo(2));
            Assert.That(store.SavedNotifications[1].ReferenceRecordId, Is.EqualTo(tomorrowCandidateId));
            Assert.That(
                store.SavedNotifications[1].DeduplicationKey,
                Is.EqualTo(ReminderNotificationFormatter.BuildCareDueDeduplicationKey(tomorrowCandidateId, new DateOnly(2026, 11, 26))));
        });
    }

    // UT-RMJ-003: Options defaults and IsDocumentGenerationRun OpenAPI CLI guard
    [Test]
    public async Task ReminderJobs_OptionsDefaultsAndIsDocumentGenerationRunGuard_PreventStartupExecution()
    {
        var defaults = new ReminderJobsOptions();

        Assert.Multiple(() =>
        {
            Assert.That(ReminderJobsOptions.SectionName, Is.EqualTo("ReminderJobs"));
            Assert.That(defaults.MaxCatchUpDays, Is.EqualTo(7));
            Assert.That(defaults.BatchSize, Is.EqualTo(50));
            Assert.That(defaults.MaxNotificationsPerCycle, Is.EqualTo(500));
            Assert.That(defaults.MaxCycleRunTime, Is.EqualTo(TimeSpan.FromMinutes(5)));
            Assert.That(defaults.LockTtl, Is.EqualTo(TimeSpan.FromMinutes(10)));
            Assert.That(defaults.ContinuationDelay, Is.EqualTo(TimeSpan.FromSeconds(30)));
            Assert.That(defaults.RetryBackoff, Is.EqualTo(TimeSpan.FromMinutes(5)));
        });

        var scopeFactory = new RecordingServiceScopeFactory(_ => new TestServiceProvider(new Dictionary<Type, object>()));
        var careLock = new CountingCareDueLock(CoordinationLockLease.FallbackProceed);
        var stageLock = new CountingStageReviewLock(CoordinationLockLease.FallbackProceed);
        var options = Microsoft.Extensions.Options.Options.Create(defaults);

        using var careJob = new CareDueReminderJob(
            scopeFactory,
            careLock,
            _timeProvider,
            options,
            new RecordingLogger<CareDueReminderJob>(),
            isDocumentGenerationRun: () => true);

        using var stageJob = new StageReviewReminderJob(
            scopeFactory,
            stageLock,
            _timeProvider,
            options,
            new RecordingLogger<StageReviewReminderJob>(),
            isDocumentGenerationRun: () => true);

        await careJob.StartAsync(CancellationToken.None);
        await stageJob.StartAsync(CancellationToken.None);

        await (careJob.ExecuteTask ?? Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(5));
        await (stageJob.ExecuteTask ?? Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(5));

        await careJob.StopAsync(CancellationToken.None);
        await stageJob.StopAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(scopeFactory.CreateScopeCallCount, Is.EqualTo(0));
            Assert.That(careLock.AcquireCallCount, Is.EqualTo(0));
            Assert.That(stageLock.AcquireCallCount, Is.EqualTo(0));
        });
    }

    // UT-RMJ-021: Notification formatting, truncation [1..1000], dd/MM/yyyy dates, DeduplicationKey, and whitelist invariants
    [Test]
    public void FormatterAndNotificationCreate_WithNormalAndMaximalStrings_EnforceLimitsAndWhitelist()
    {
        var userId = Guid.NewGuid();
        var expectedCareId = Guid.NewGuid();
        var stageId = Guid.NewGuid();
        var seasonId = Guid.NewGuid();
        var targetDate = new DateOnly(2026, 11, 25);
        var createdAt = new DateTimeOffset(2026, 11, 24, 22, 0, 0, TimeSpan.Zero);

        var normalCareContent = ReminderNotificationFormatter.FormatCareDueContent(
            "Drip Irrigation",
            "Spring Mango 2026",
            "Zone A",
            targetDate);

        var noZoneStageContent = ReminderNotificationFormatter.FormatStageReviewContent(
            "Flowering",
            "Spring Mango 2026",
            null,
            targetDate);

        var maxCareType = new string('C', 100);
        var maxStageName = new string('S', 200);
        var maxSeasonName = new string('M', 200);
        var maxZoneName = new string('Z', 200);

        var longCareContent = ReminderNotificationFormatter.FormatCareDueContent(
            maxCareType + new string('X', 500),
            maxSeasonName,
            maxZoneName,
            targetDate);

        var longStageContent = ReminderNotificationFormatter.FormatStageReviewContent(
            maxStageName + new string('Y', 500),
            maxSeasonName,
            maxZoneName,
            targetDate);

        var careDedupKey = ReminderNotificationFormatter.BuildCareDueDeduplicationKey(expectedCareId, targetDate);
        var stageDedupKey = ReminderNotificationFormatter.BuildStageReviewDeduplicationKey(stageId, targetDate);

        var careNotification = Notification.Create(
            userId,
            ReminderNotificationFormatter.CareDueEventType,
            longCareContent,
            createdAt,
            RecordTypeWhitelist.ExpectedCare,
            expectedCareId,
            careDedupKey);

        var stageNotification = Notification.Create(
            userId,
            ReminderNotificationFormatter.StageReviewEventType,
            longStageContent,
            createdAt,
            RecordTypeWhitelist.CropSeason,
            seasonId,
            stageDedupKey);

        var adHocNotification = Notification.Create(
            userId,
            "TaskDue",
            "Manual ad-hoc notification remains nullable for DeduplicationKey.",
            createdAt,
            RecordTypeWhitelist.ExpectedCare,
            expectedCareId);

        Assert.Multiple(() =>
        {
            Assert.That(normalCareContent, Does.Contain("Drip Irrigation"));
            Assert.That(normalCareContent, Does.Contain("Spring Mango 2026"));
            Assert.That(normalCareContent, Does.Contain("Zone A"));
            Assert.That(normalCareContent, Does.Contain("25/11/2026"));

            Assert.That(noZoneStageContent, Does.Contain("Flowering"));
            Assert.That(noZoneStageContent, Does.Contain("Spring Mango 2026"));
            Assert.That(noZoneStageContent, Does.Contain("25/11/2026"));

            Assert.That(longCareContent.Length, Is.InRange(1, Notification.MaxContentLength));
            Assert.That(longStageContent.Length, Is.InRange(1, Notification.MaxContentLength));

            Assert.That(ReminderNotificationFormatter.CareDueEventType.Length, Is.LessThanOrEqualTo(Notification.MaxEventTypeLength));
            Assert.That(ReminderNotificationFormatter.StageReviewEventType.Length, Is.LessThanOrEqualTo(Notification.MaxEventTypeLength));
            Assert.That(RecordTypeWhitelist.IsAllowed(RecordTypeWhitelist.ExpectedCare), Is.True);
            Assert.That(RecordTypeWhitelist.IsAllowed(RecordTypeWhitelist.CropSeason), Is.True);

            Assert.That(careDedupKey, Is.EqualTo($"JOB02:CareDue:{expectedCareId:N}:2026-11-25"));
            Assert.That(stageDedupKey, Is.EqualTo($"JOB03:StageReview:{stageId:N}:2026-11-25"));
            Assert.That(careDedupKey.Length, Is.LessThanOrEqualTo(Notification.MaxDeduplicationKeyLength));
            Assert.That(stageDedupKey.Length, Is.LessThanOrEqualTo(Notification.MaxDeduplicationKeyLength));

            Assert.That(careNotification.DeduplicationKey, Is.EqualTo(careDedupKey));
            Assert.That(stageNotification.DeduplicationKey, Is.EqualTo(stageDedupKey));
            Assert.That(adHocNotification.DeduplicationKey, Is.Null);

            Assert.That(
                () => Notification.Create(
                    userId,
                    ReminderNotificationFormatter.CareDueEventType,
                    normalCareContent,
                    createdAt,
                    RecordTypeWhitelist.ExpectedCare,
                    expectedCareId,
                    new string('K', Notification.MaxDeduplicationKeyLength + 1)),
                Throws.InstanceOf<ArgumentException>());
        });
    }

    // UT-RMJ-022 (1/3): NotAcquired skips cycle executor completely without creating DI scopes
    [Test]
    public async Task ReminderJobs_WhenLockNotAcquired_SkipCycleWithoutCreatingScopes()
    {
        var delayStartedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var observableTime = new ObservableTimeProvider(_timeProvider, delay =>
        {
            if (delay > TimeSpan.Zero)
            {
                delayStartedTcs.TrySetResult();
            }
        });

        var scopeFactory = new RecordingServiceScopeFactory(_ => new TestServiceProvider(new Dictionary<Type, object>()));
        var careLock = new CountingCareDueLock(CoordinationLockLease.NotAcquired);
        var options = Microsoft.Extensions.Options.Options.Create(new ReminderJobsOptions());

        using var careJob = new CareDueReminderJob(
            scopeFactory,
            careLock,
            observableTime,
            options,
            new RecordingLogger<CareDueReminderJob>(),
            isDocumentGenerationRun: () => false);

        await careJob.StartAsync(CancellationToken.None);
        await delayStartedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await careJob.StopAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(careLock.AcquireCallCount, Is.EqualTo(1));
            Assert.That(scopeFactory.CreateScopeCallCount, Is.EqualTo(0));
        });

        var stageDelayTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stageTime = new ObservableTimeProvider(_timeProvider, delay =>
        {
            if (delay > TimeSpan.Zero)
            {
                stageDelayTcs.TrySetResult();
            }
        });
        var stageScopeFactory = new RecordingServiceScopeFactory(_ => new TestServiceProvider(new Dictionary<Type, object>()));
        var stageLock = new CountingStageReviewLock(CoordinationLockLease.NotAcquired);

        using var stageJob = new StageReviewReminderJob(
            stageScopeFactory,
            stageLock,
            stageTime,
            options,
            new RecordingLogger<StageReviewReminderJob>(),
            isDocumentGenerationRun: () => false);

        await stageJob.StartAsync(CancellationToken.None);
        await stageDelayTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await stageJob.StopAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(stageLock.AcquireCallCount, Is.EqualTo(1));
            Assert.That(stageScopeFactory.CreateScopeCallCount, Is.EqualTo(0));
        });
    }

    // UT-RMJ-022 (2/3): Redis missing or throwing on StringSetAsync returns FallbackProceed, logs safe code without secrets, and allows cycle
    [Test]
    public async Task RedisCoordinationLocks_WhenMissingOrRedisThrowsOnAcquire_FallbackProceedsAndLogsSafely()
    {
        var emptyProvider = new TestServiceProvider(new Dictionary<Type, object>());
        var redisOptions = Microsoft.Extensions.Options.Options.Create(new RedisOptions { KeyPrefix = "test:rmj:" });
        var jobOptions = Microsoft.Extensions.Options.Options.Create(new ReminderJobsOptions());

        var missingCareLock = new RedisCareDueReminderCoordinationLock(
            emptyProvider,
            redisOptions,
            jobOptions,
            new RecordingLogger<RedisCareDueReminderCoordinationLock>());

        await using var missingLease = await missingCareLock.TryAcquireAsync(CancellationToken.None);
        Assert.That(missingLease.ShouldProceed, Is.True);

        const string secretFragment = "SuperSecretRedisPassword_DO_NOT_LOG";
        var failingDb = FakeRedisDatabaseProxy.Create(
            onStringSet: (_, _, _) => throw new RedisException($"Connection failed auth={secretFragment} host=10.1.2.3"));
        var failingMultiplexer = FakeConnectionMultiplexerProxy.Create(failingDb);
        var redisProvider = new TestServiceProvider(new Dictionary<Type, object>
        {
            [typeof(IConnectionMultiplexer)] = failingMultiplexer
        });

        var careLogger = new RecordingLogger<RedisCareDueReminderCoordinationLock>();
        var stageLogger = new RecordingLogger<RedisStageReviewReminderCoordinationLock>();

        var careLock = new RedisCareDueReminderCoordinationLock(redisProvider, redisOptions, jobOptions, careLogger);
        var stageLock = new RedisStageReviewReminderCoordinationLock(redisProvider, redisOptions, jobOptions, stageLogger);

        await using var careLease = await careLock.TryAcquireAsync(CancellationToken.None);
        await using var stageLease = await stageLock.TryAcquireAsync(CancellationToken.None);

        var executorCalled = false;
        var delayStartedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var observableTime = new ObservableTimeProvider(_timeProvider, delay =>
        {
            if (delay > TimeSpan.Zero)
            {
                delayStartedTcs.TrySetResult();
            }
        });

        var scopeFactory = new RecordingServiceScopeFactory(_ => new TestServiceProvider(new Dictionary<Type, object>
        {
            [typeof(ICareDueReminderCycleExecutor)] = new DelegateCareDueCycleExecutor(_ =>
            {
                executorCalled = true;
                return Task.FromResult(new ReminderCycleResult(Guid.Empty, false, 0, 0, 0, 0, 0, 0));
            })
        }));

        using var job = new CareDueReminderJob(
            scopeFactory,
            careLock,
            observableTime,
            jobOptions,
            new RecordingLogger<CareDueReminderJob>(),
            isDocumentGenerationRun: () => false);

        await job.StartAsync(CancellationToken.None);
        await delayStartedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await job.StopAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(careLease.ShouldProceed, Is.True);
            Assert.That(stageLease.ShouldProceed, Is.True);
            Assert.That(executorCalled, Is.True);
            Assert.That(careLogger.Entries, Is.Not.Empty);
            Assert.That(stageLogger.Entries, Is.Not.Empty);
            Assert.That(careLogger.Entries.All(e => !e.FormattedMessage.Contains(secretFragment, StringComparison.Ordinal)), Is.True);
            Assert.That(careLogger.Entries.All(e => !e.FormattedMessage.Contains("10.1.2.3", StringComparison.Ordinal)), Is.True);
            Assert.That(stageLogger.Entries.All(e => !e.FormattedMessage.Contains(secretFragment, StringComparison.Ordinal)), Is.True);
        });
    }

    // UT-RMJ-022 (3/3): StringSetAsync returns false => NotAcquired without Lua release; DisposeAsync swallows RedisException on Lua DEL
    [Test]
    public async Task RedisCoordinationLocks_WhenContendedOrReleaseThrows_HandlesLockLifecycleCleanly()
    {
        var redisOptions = Microsoft.Extensions.Options.Options.Create(new RedisOptions { KeyPrefix = "test:rmj:" });
        var jobOptions = Microsoft.Extensions.Options.Options.Create(new ReminderJobsOptions
        {
            LockTtl = TimeSpan.FromMinutes(10)
        });

        var contendedLuaCalls = 0;
        var contendedDb = FakeRedisDatabaseProxy.Create(
            onStringSet: (_, _, _) => false,
            onScriptEvaluate: (_, _, _) =>
            {
                contendedLuaCalls++;
                return Task.FromResult(RedisResult.Create(0));
            });

        var contendedProvider = new TestServiceProvider(new Dictionary<Type, object>
        {
            [typeof(IConnectionMultiplexer)] = FakeConnectionMultiplexerProxy.Create(contendedDb)
        });

        var contendedLock = new RedisCareDueReminderCoordinationLock(
            contendedProvider,
            redisOptions,
            jobOptions,
            new RecordingLogger<RedisCareDueReminderCoordinationLock>());

        await using (var lease = await contendedLock.TryAcquireAsync(CancellationToken.None))
        {
            Assert.That(lease.ShouldProceed, Is.False);
        }

        Assert.That(contendedLuaCalls, Is.EqualTo(0));

        string? capturedKey = null;
        TimeSpan? capturedExpiry = null;
        var releaseLuaCalls = 0;
        const string releaseSecret = "InternalRedisEndpointSecret_99";

        var releaseFailingDb = FakeRedisDatabaseProxy.Create(
            onStringSet: (key, expiry, _) =>
            {
                capturedKey = key;
                capturedExpiry = expiry;
                return true;
            },
            onScriptEvaluate: (_, _, _) =>
            {
                releaseLuaCalls++;
                throw new RedisException($"Release timed out against {releaseSecret}");
            });

        var releaseProvider = new TestServiceProvider(new Dictionary<Type, object>
        {
            [typeof(IConnectionMultiplexer)] = FakeConnectionMultiplexerProxy.Create(releaseFailingDb)
        });

        var releaseLogger = new RecordingLogger<RedisStageReviewReminderCoordinationLock>();
        var stageLock = new RedisStageReviewReminderCoordinationLock(
            releaseProvider,
            redisOptions,
            jobOptions,
            releaseLogger);

        var acquiredLease = await stageLock.TryAcquireAsync(CancellationToken.None);
        Assert.That(acquiredLease.ShouldProceed, Is.True);
        Assert.DoesNotThrowAsync(async () => await acquiredLease.DisposeAsync());

        Assert.Multiple(() =>
        {
            Assert.That(capturedKey, Is.EqualTo("test:rmj:" + RedisStageReviewReminderCoordinationLock.LockKeySuffix));
            Assert.That(capturedExpiry, Is.EqualTo(TimeSpan.FromMinutes(10)));
            Assert.That(releaseLuaCalls, Is.EqualTo(1));
            Assert.That(releaseLogger.Entries.All(e => !e.FormattedMessage.Contains(releaseSecret, StringComparison.Ordinal)), Is.True);
        });
    }

    private sealed class InMemoryCareDueStoreForScheduleTest(IReadOnlyList<CareDueReminderCandidate> candidates)
        : ICareDueReminderStore
    {
        private readonly HashSet<string> _keys = new(StringComparer.Ordinal);
        public List<Notification> SavedNotifications { get; } = [];

        public Task<IReadOnlyList<CareDueReminderCandidate>> GetCandidateBatchAsync(
            Guid lastProcessedId,
            int batchSize,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<CareDueReminderCandidate> batch = candidates
                .Where(c => c.ExpectedCareId > lastProcessedId)
                .OrderBy(c => c.ExpectedCareId)
                .Take(batchSize)
                .ToList();
            return Task.FromResult(batch);
        }

        public Task<bool> ExistsByDeduplicationKeyAsync(string deduplicationKey, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(_keys.Contains(deduplicationKey));
        }

        public Task<NotificationPersistenceOutcome> SaveNotificationAsync(
            Notification notification,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (notification.DeduplicationKey is not null && !_keys.Add(notification.DeduplicationKey))
            {
                return Task.FromResult(NotificationPersistenceOutcome.Deduplicated);
            }

            SavedNotifications.Add(notification);
            return Task.FromResult(NotificationPersistenceOutcome.Created);
        }
    }
}

internal sealed class TestServiceProvider(IReadOnlyDictionary<Type, object> services) : IServiceProvider
{
    public object? GetService(Type serviceType)
    {
        return services.TryGetValue(serviceType, out var service) ? service : null;
    }
}

internal sealed class RecordingServiceScopeFactory(Func<int, IServiceProvider> providerFactory) : IServiceScopeFactory
{
    public int CreateScopeCallCount { get; private set; }
    public int DisposedScopeCount { get; private set; }

    public IServiceScope CreateScope()
    {
        CreateScopeCallCount++;
        return new RecordingServiceScope(
            providerFactory(CreateScopeCallCount),
            () => DisposedScopeCount++);
    }

    internal sealed class RecordingServiceScope(IServiceProvider serviceProvider, Action onDispose)
        : IServiceScope, IAsyncDisposable
    {
        private int _disposed;

        public IServiceProvider ServiceProvider { get; } = serviceProvider;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                onDispose();
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

internal sealed class ObservableTimeProvider(TimeProvider inner, Action<TimeSpan>? onTimerCreated = null) : TimeProvider
{
    public override TimeZoneInfo LocalTimeZone => inner.LocalTimeZone;

    public override DateTimeOffset GetUtcNow() => inner.GetUtcNow();

    public override long GetTimestamp() => inner.GetTimestamp();

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = inner.CreateTimer(callback, state, dueTime, period);
        onTimerCreated?.Invoke(dueTime);
        return timer;
    }
}

internal sealed record CapturedLogEntry(
    LogLevel Level,
    EventId EventId,
    string FormattedMessage,
    Exception? Exception,
    IReadOnlyList<KeyValuePair<string, object?>> StateValues);

internal sealed class RecordingLogger<T> : ILogger<T>
{
    public List<CapturedLogEntry> Entries { get; } = [];

    public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        var values = state as IReadOnlyList<KeyValuePair<string, object?>> ?? [];
        Entries.Add(new CapturedLogEntry(logLevel, eventId, formatter(state, exception), exception, values.ToList()));
    }

    private sealed class NullScope : IDisposable
    {
        public static readonly NullScope Instance = new();
        public void Dispose() { }
    }
}

internal sealed class CountingCareDueLock(Func<CoordinationLockLease> factory) : ICareDueReminderCoordinationLock
{
    public int AcquireCallCount { get; private set; }

    public ValueTask<CoordinationLockLease> TryAcquireAsync(CancellationToken cancellationToken)
    {
        AcquireCallCount++;
        return ValueTask.FromResult(factory());
    }
}

internal sealed class CountingStageReviewLock(Func<CoordinationLockLease> factory) : IStageReviewReminderCoordinationLock
{
    public int AcquireCallCount { get; private set; }

    public ValueTask<CoordinationLockLease> TryAcquireAsync(CancellationToken cancellationToken)
    {
        AcquireCallCount++;
        return ValueTask.FromResult(factory());
    }
}

internal sealed class DelegateCareDueCycleExecutor(Func<Guid, Task<ReminderCycleResult>> executeAsync)
    : ICareDueReminderCycleExecutor
{
    public Task<ReminderCycleResult> ExecuteCycleAsync(Guid lastProcessedId, CancellationToken stoppingToken)
        => executeAsync(lastProcessedId);
}

public class FakeConnectionMultiplexerProxy : DispatchProxy
{
    private IDatabase _database = null!;

    public static IConnectionMultiplexer Create(IDatabase database)
    {
        var proxy = Create<IConnectionMultiplexer, FakeConnectionMultiplexerProxy>();
        ((FakeConnectionMultiplexerProxy)(object)proxy)._database = database;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod?.Name == nameof(IConnectionMultiplexer.GetDatabase))
        {
            return _database;
        }

        if (targetMethod?.Name == nameof(IConnectionMultiplexer.IsConnected))
        {
            return true;
        }

        throw new NotSupportedException($"Unexpected IConnectionMultiplexer call: {targetMethod?.Name}");
    }
}

public class FakeRedisDatabaseProxy : DispatchProxy
{
    private Func<string, TimeSpan?, When, bool>? _onStringSet;
    private Func<string, RedisKey[], RedisValue[], Task<RedisResult>>? _onScriptEvaluate;

    public static IDatabase Create(
        Func<string, TimeSpan?, When, bool>? onStringSet = null,
        Func<string, RedisKey[], RedisValue[], Task<RedisResult>>? onScriptEvaluate = null)
    {
        var proxy = Create<IDatabase, FakeRedisDatabaseProxy>();
        var instance = (FakeRedisDatabaseProxy)(object)proxy;
        instance._onStringSet = onStringSet;
        instance._onScriptEvaluate = onScriptEvaluate;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        var arguments = args ?? [];

        if (targetMethod?.Name == nameof(IDatabase.StringSetAsync))
        {
            var key = arguments.OfType<RedisKey>().FirstOrDefault().ToString();
            var expiry = arguments.OfType<TimeSpan?>().FirstOrDefault()
                ?? arguments.Where(a => a is TimeSpan).Cast<TimeSpan>().Cast<TimeSpan?>().FirstOrDefault();
            var when = arguments.OfType<When>().FirstOrDefault();
            var result = _onStringSet?.Invoke(key, expiry, when) ?? false;
            return Task.FromResult(result);
        }

        if (targetMethod?.Name == nameof(IDatabase.ScriptEvaluateAsync))
        {
            var script = arguments.OfType<string>().FirstOrDefault() ?? string.Empty;
            var keys = arguments.OfType<RedisKey[]>().FirstOrDefault() ?? [];
            var values = arguments.OfType<RedisValue[]>().FirstOrDefault() ?? [];
            return _onScriptEvaluate?.Invoke(script, keys, values) ?? Task.FromResult(RedisResult.Create(1));
        }

        throw new NotSupportedException($"Unexpected IDatabase call: {targetMethod?.Name}");
    }
}
