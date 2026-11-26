using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Reflection;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure;
using HQSCare.Infrastructure.BackgroundJobs;
using HQSCare.Infrastructure.Security;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NUnit.Framework;
using StackExchange.Redis;
using StackExchange.Redis.Maintenance;
using StackExchange.Redis.Profiling;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public sealed class SeasonalCarePlanEffectiveAdjustmentProcessorTests
{
    [Test]
    public void ComputeNextWakeDelay_BeforeAndAfterVietnamMidnight_ReturnsNearestBoundary()
    {
        var beforeMidnightUtc = new DateTimeOffset(2026, 11, 17, 16, 50, 0, TimeSpan.Zero);
        var justBeforeTargetUtc = new DateTimeOffset(2026, 11, 17, 17, 0, 4, TimeSpan.Zero);
        var exactTargetUtc = new DateTimeOffset(2026, 11, 17, 17, 0, 5, TimeSpan.Zero);
        var middayUtc = new DateTimeOffset(2026, 11, 17, 12, 0, 0, TimeSpan.Zero);

        Assert.Multiple(() =>
        {
            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.ComputeNextWakeDelay(beforeMidnightUtc),
                Is.EqualTo(TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(5)));

            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.ComputeNextWakeDelay(justBeforeTargetUtc),
                Is.EqualTo(TimeSpan.FromSeconds(1)));

            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.ComputeNextWakeDelay(exactTargetUtc),
                Is.EqualTo(SeasonalCarePlanEffectiveAdjustmentProcessor.CadenceInterval));

            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.ComputeNextWakeDelay(middayUtc),
                Is.EqualTo(SeasonalCarePlanEffectiveAdjustmentProcessor.CadenceInterval));
        });
    }

    [Test]
    public async Task ExecuteAsync_RunsStartupCatchUp_AdvancesCursor_SkipsWithoutLock_AndCancelsCleanly()
    {
        var startUtc = new DateTimeOffset(2026, 11, 17, 12, 0, 0, TimeSpan.Zero);
        using var timeProvider = new ControlledTimeProvider(startUtc);
        var season1Id = Guid.Parse("11111111-1111-1111-1111-111111111111");

        var coordinationLock = new FakeCoordinationLock([true, false, true]);
        var executor = new FakeCycleExecutor([season1Id, Guid.Empty]);
        var logger = new CapturingLogger<SeasonalCarePlanEffectiveAdjustmentProcessor>();

        var services = new ServiceCollection();
        services.AddScoped<ISeasonalCarePlanAdjustmentCoordinationLock>(_ => coordinationLock);
        services.AddScoped<ISeasonalCarePlanAdjustmentCycleExecutor>(_ => executor);
        await using var provider = services.BuildServiceProvider();

        var worker = new SeasonalCarePlanEffectiveAdjustmentProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            timeProvider,
            logger);

        using var cts = new CancellationTokenSource();
        var runTask = worker.StartAsync(cts.Token);

        await timeProvider.WaitForDueTimeCountAsync(
            SeasonalCarePlanEffectiveAdjustmentProcessor.CadenceInterval,
            1,
            TimeSpan.FromSeconds(5));
        Assert.Multiple(() =>
        {
            Assert.That(executor.CursorInputs, Is.EqualTo(new[] { Guid.Empty }));
            Assert.That(coordinationLock.AcquireTtls, Has.Count.EqualTo(1));
            Assert.That(coordinationLock.AcquireTtls[0], Is.EqualTo(SeasonalCarePlanEffectiveAdjustmentProcessor.LockTtl));
            Assert.That(coordinationLock.DisposedCount, Is.EqualTo(1));
            Assert.That(
                timeProvider.RecordedDueTimes.Count(d => d == SeasonalCarePlanEffectiveAdjustmentProcessor.MaxCycleRunTime),
                Is.EqualTo(1));
        });

        timeProvider.Advance(TimeSpan.FromMinutes(30));
        await timeProvider.WaitForDueTimeCountAsync(
            SeasonalCarePlanEffectiveAdjustmentProcessor.CadenceInterval,
            2,
            TimeSpan.FromSeconds(5));
        Assert.Multiple(() =>
        {
            Assert.That(coordinationLock.AcquireTtls, Has.Count.EqualTo(2));
            Assert.That(executor.CursorInputs, Has.Count.EqualTo(1));
            Assert.That(coordinationLock.DisposedCount, Is.EqualTo(2));
        });

        timeProvider.Advance(TimeSpan.FromMinutes(30));
        await timeProvider.WaitForDueTimeCountAsync(
            SeasonalCarePlanEffectiveAdjustmentProcessor.CadenceInterval,
            3,
            TimeSpan.FromSeconds(5));
        Assert.Multiple(() =>
        {
            Assert.That(coordinationLock.AcquireTtls, Has.Count.EqualTo(3));
            Assert.That(executor.CursorInputs, Is.EqualTo(new[] { Guid.Empty, season1Id }));
            Assert.That(coordinationLock.DisposedCount, Is.EqualTo(3));
        });

        await cts.CancelAsync();
        await worker.StopAsync(CancellationToken.None);
        await runTask;

        Assert.That(logger.Entries.Any(e => e.Level == LogLevel.Error), Is.False);
    }

    [Test]
    public async Task ExecuteAsync_WhenCycleBudgetElapsed_CancelsTokenViaTimeProvider_AndYieldsWithoutErrorLog()
    {
        var startUtc = new DateTimeOffset(2026, 11, 17, 12, 0, 0, TimeSpan.Zero);
        using var timeProvider = new ControlledTimeProvider(startUtc);
        var resumedSeasonId = Guid.Parse("22222222-2222-2222-2222-222222222222");

        var coordinationLock = new FakeCoordinationLock([true, true]);
        using var executor = new BudgetYieldingCycleExecutor(resumedSeasonId);
        var logger = new CapturingLogger<SeasonalCarePlanEffectiveAdjustmentProcessor>();

        var services = new ServiceCollection();
        services.AddScoped<ISeasonalCarePlanAdjustmentCoordinationLock>(_ => coordinationLock);
        services.AddScoped<ISeasonalCarePlanAdjustmentCycleExecutor>(_ => executor);
        await using var provider = services.BuildServiceProvider();

        var worker = new SeasonalCarePlanEffectiveAdjustmentProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            timeProvider,
            logger);

        using var cts = new CancellationTokenSource();
        var runTask = worker.StartAsync(cts.Token);

        await executor.WaitForCycleEnteredAsync(TimeSpan.FromSeconds(5));
        await timeProvider.WaitForDueTimeCountAsync(
            SeasonalCarePlanEffectiveAdjustmentProcessor.MaxCycleRunTime,
            1,
            TimeSpan.FromSeconds(5));

        Assert.That(executor.FirstTokenCancelledDuringWait, Is.False);

        timeProvider.Advance(SeasonalCarePlanEffectiveAdjustmentProcessor.MaxCycleRunTime);

        await timeProvider.WaitForDueTimeCountAsync(
            SeasonalCarePlanEffectiveAdjustmentProcessor.CadenceInterval,
            1,
            TimeSpan.FromSeconds(5));

        Assert.Multiple(() =>
        {
            Assert.That(executor.ObservedBudgetCancelled, Is.True);
            Assert.That(logger.Entries.Any(e => e.Level == LogLevel.Error), Is.False);
        });

        timeProvider.Advance(TimeSpan.FromMinutes(30));
        await timeProvider.WaitForDueTimeCountAsync(
            SeasonalCarePlanEffectiveAdjustmentProcessor.CadenceInterval,
            2,
            TimeSpan.FromSeconds(5));

        Assert.That(executor.CursorInputs, Is.EqualTo(new[] { Guid.Empty, resumedSeasonId }));

        await cts.CancelAsync();
        await worker.StopAsync(CancellationToken.None);
        await runTask;
    }

    [Test]
    public async Task ExecuteAsync_WhenExecutorThrows_DoesNotLogRawExceptionText_AndResumesNextCadence()
    {
        var startUtc = new DateTimeOffset(2026, 11, 17, 12, 0, 0, TimeSpan.Zero);
        using var timeProvider = new ControlledTimeProvider(startUtc);
        const string sensitiveMessage = "Server=prod-db;Password=TopSecretPassword123;";

        var coordinationLock = new FakeCoordinationLock([true, true]);
        var executor = new ThrowingThenSuccessCycleExecutor(new InvalidOperationException(sensitiveMessage));
        var logger = new CapturingLogger<SeasonalCarePlanEffectiveAdjustmentProcessor>();

        var services = new ServiceCollection();
        services.AddScoped<ISeasonalCarePlanAdjustmentCoordinationLock>(_ => coordinationLock);
        services.AddScoped<ISeasonalCarePlanAdjustmentCycleExecutor>(_ => executor);
        await using var provider = services.BuildServiceProvider();

        var worker = new SeasonalCarePlanEffectiveAdjustmentProcessor(
            provider.GetRequiredService<IServiceScopeFactory>(),
            timeProvider,
            logger);

        using var cts = new CancellationTokenSource();
        await worker.StartAsync(cts.Token);

        await timeProvider.WaitForDueTimeCountAsync(
            SeasonalCarePlanEffectiveAdjustmentProcessor.CadenceInterval,
            1,
            TimeSpan.FromSeconds(5));
        Assert.Multiple(() =>
        {
            Assert.That(coordinationLock.DisposedCount, Is.EqualTo(1));
            Assert.That(logger.Entries.Any(e => e.Level == LogLevel.Error), Is.True);
            Assert.That(logger.Entries.Any(e => e.Message.Contains("TopSecretPassword123", StringComparison.Ordinal)), Is.False);
        });

        timeProvider.Advance(TimeSpan.FromMinutes(30));
        await timeProvider.WaitForDueTimeCountAsync(
            SeasonalCarePlanEffectiveAdjustmentProcessor.CadenceInterval,
            2,
            TimeSpan.FromSeconds(5));
        Assert.That(executor.InvocationCount, Is.EqualTo(2));

        await cts.CancelAsync();
        await worker.StopAsync(CancellationToken.None);
    }

    [Test]
    public async Task RedisCoordinationLock_WhenMultiplexerUnavailableOrFaults_FallsBackToProceedAndWhenContended_Skips()
    {
        var options = Options.Create(new RedisOptions { KeyPrefix = "hqscare:test" });
        var logger = new CapturingLogger<RedisSeasonalCarePlanAdjustmentCoordinationLock>();

        await using var emptyProvider = new ServiceCollection().BuildServiceProvider();
        var missingLock = new RedisSeasonalCarePlanAdjustmentCoordinationLock(emptyProvider, options, logger);

        await using (var missingLease = await missingLock.TryAcquireAsync(SeasonalCarePlanEffectiveAdjustmentProcessor.LockTtl, CancellationToken.None))
        {
            Assert.That(missingLease.ShouldProceed, Is.True);
        }

        var throwingServices = new ServiceCollection();
        throwingServices.AddSingleton<IConnectionMultiplexer>(new FaultingConnectionMultiplexer());
        await using var throwingProvider = throwingServices.BuildServiceProvider();
        var faultingLock = new RedisSeasonalCarePlanAdjustmentCoordinationLock(throwingProvider, options, logger);

        await using (var faultLease = await faultingLock.TryAcquireAsync(SeasonalCarePlanEffectiveAdjustmentProcessor.LockTtl, CancellationToken.None))
        {
            Assert.That(faultLease.ShouldProceed, Is.True);
        }

        Assert.That(logger.Entries.Any(e => e.Message.Contains("FaultingMultiplexerSecret", StringComparison.Ordinal)), Is.False);

        var contendedServices = new ServiceCollection();
        var contendedDb = RedisDatabaseProxy.Create(acquireResult: false, out var contendedState);
        contendedServices.AddSingleton<IConnectionMultiplexer>(new FakeConnectionMultiplexer(contendedDb));
        await using var contendedProvider = contendedServices.BuildServiceProvider();
        var contendedLock = new RedisSeasonalCarePlanAdjustmentCoordinationLock(contendedProvider, options, logger);

        await using (var contendedLease = await contendedLock.TryAcquireAsync(SeasonalCarePlanEffectiveAdjustmentProcessor.LockTtl, CancellationToken.None))
        {
            Assert.That(contendedLease.ShouldProceed, Is.False);
        }

        Assert.That(contendedState.LuaReleaseCallCount, Is.EqualTo(0));

        var acquiredServices = new ServiceCollection();
        var acquiredDb = RedisDatabaseProxy.Create(acquireResult: true, out var acquiredState);
        acquiredServices.AddSingleton<IConnectionMultiplexer>(new FakeConnectionMultiplexer(acquiredDb));
        await using var acquiredProvider = acquiredServices.BuildServiceProvider();
        var acquiredLock = new RedisSeasonalCarePlanAdjustmentCoordinationLock(acquiredProvider, options, logger);

        await using (var acquiredLease = await acquiredLock.TryAcquireAsync(SeasonalCarePlanEffectiveAdjustmentProcessor.LockTtl, CancellationToken.None))
        {
            Assert.That(acquiredLease.ShouldProceed, Is.True);
        }

        Assert.Multiple(() =>
        {
            Assert.That(acquiredState.LastSetKey, Is.EqualTo($"hqscare:test:{SeasonalCarePlanEffectiveAdjustmentProcessor.LockKeySuffix}"));
            Assert.That(acquiredState.LuaReleaseCallCount, Is.EqualTo(1));
        });
    }

    [Test]
    public void IsOneTimeDateOutOfActiveSeasonBounds_EvaluatesStartAndEndBoundaries()
    {
        var startDate = new DateOnly(2026, 3, 1);
        var endDate = new DateOnly(2026, 6, 30);

        Assert.Multiple(() =>
        {
            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.IsOneTimeDateOutOfActiveSeasonBounds(
                    new DateOnly(2026, 2, 28), startDate, endDate),
                Is.True);
            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.IsOneTimeDateOutOfActiveSeasonBounds(
                    new DateOnly(2026, 7, 1), startDate, endDate),
                Is.True);
            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.IsOneTimeDateOutOfActiveSeasonBounds(
                    startDate, startDate, endDate),
                Is.False);
            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.IsOneTimeDateOutOfActiveSeasonBounds(
                    endDate, startDate, endDate),
                Is.False);
            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.IsOneTimeDateOutOfActiveSeasonBounds(
                    new DateOnly(2026, 8, 15), startDate, null),
                Is.False);
            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.IsOneTimeDateOutOfActiveSeasonBounds(
                    new DateOnly(2026, 1, 1), null, null),
                Is.False);
        });
    }

    [Test]
    public void ResolveNextPageCursor_HandlesFullPageWrapAndIncompleteBoundaries()
    {
        var previousCursor = Guid.Parse("10000000-0000-0000-0000-000000000000");
        var s1 = Guid.Parse("20000000-0000-0000-0000-000000000000");
        var s2 = Guid.Parse("30000000-0000-0000-0000-000000000000");
        var s3 = Guid.Parse("40000000-0000-0000-0000-000000000000");

        Assert.Multiple(() =>
        {
            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.ResolveNextPageCursor(
                    [], batchSize: 50, previousCursor, null, stoppedEarlyOrIncomplete: false),
                Is.EqualTo(Guid.Empty));

            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.ResolveNextPageCursor(
                    [s1, s2, s3], batchSize: 50, previousCursor, s3, stoppedEarlyOrIncomplete: false),
                Is.EqualTo(Guid.Empty));

            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.ResolveNextPageCursor(
                    [s1, s2, s3], batchSize: 3, previousCursor, s3, stoppedEarlyOrIncomplete: false),
                Is.EqualTo(s3));

            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.ResolveNextPageCursor(
                    [s1, s2, s3], batchSize: 50, previousCursor, null, stoppedEarlyOrIncomplete: true),
                Is.EqualTo(previousCursor));

            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.ResolveNextPageCursor(
                    [s1, s2, s3], batchSize: 50, previousCursor, s2, stoppedEarlyOrIncomplete: true),
                Is.EqualTo(s2));
        });
    }

    [Test]
    public void ResolveChangeHistoryReason_UsesSystemReasonWhenSuperseded_AndUserReasonWhenApplied()
    {
        Assert.Multiple(() =>
        {
            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.ResolveChangeHistoryReason(
                    CarePlanAdjustmentStatus.Superseded,
                    SeasonalCarePlanEffectiveAdjustmentProcessor.ClosedSeasonSupersedeReason,
                    "Farmer requested interval change"),
                Is.EqualTo(SeasonalCarePlanEffectiveAdjustmentProcessor.ClosedSeasonSupersedeReason));

            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.ResolveChangeHistoryReason(
                    CarePlanAdjustmentStatus.Superseded,
                    SeasonalCarePlanEffectiveAdjustmentProcessor.OneTimeOutOfBoundsSupersedeReason,
                    "Farmer requested date change"),
                Is.EqualTo(SeasonalCarePlanEffectiveAdjustmentProcessor.OneTimeOutOfBoundsSupersedeReason));

            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.ResolveChangeHistoryReason(
                    CarePlanAdjustmentStatus.Applied,
                    null,
                    "Farmer requested interval change"),
                Is.EqualTo("Farmer requested interval change"));
        });
    }

    [Test]
    public void SafeFailureCodeMappers_MapDomainAndTransientErrorsToAllowedCatalogCodes()
    {
        Assert.Multiple(() =>
        {
            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.MapDomainErrorToSafeFailureCode(CropSeasonErrors.CareActionNotFound),
                Is.EqualTo(CarePlanAdjustment.SafeFailureCodes.CareActionNotFound));
            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.MapDomainErrorToSafeFailureCode(CropSeasonErrors.TargetStageMismatch),
                Is.EqualTo(CarePlanAdjustment.SafeFailureCodes.TargetStageMismatch));
            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.MapDomainErrorToSafeFailureCode(CropSeasonErrors.StageNotFound),
                Is.EqualTo(CarePlanAdjustment.SafeFailureCodes.TargetStageMismatch));
            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.MapDomainErrorToSafeFailureCode(CropSeasonErrors.LifecycleStageNotFound),
                Is.EqualTo(CarePlanAdjustment.SafeFailureCodes.TargetStageMismatch));
            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.MapDomainErrorToSafeFailureCode(CropSeasonErrors.InvalidAdjustmentPayload),
                Is.EqualTo(CarePlanAdjustment.SafeFailureCodes.InvalidAdjustmentState));

            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.MapExceptionToSafeFailureCode(new TimeoutException("timed out")),
                Is.EqualTo(CarePlanAdjustment.SafeFailureCodes.TransientTimeout));
            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.MapExceptionToSafeFailureCode(new OperationCanceledException("budget exceeded")),
                Is.EqualTo(CarePlanAdjustment.SafeFailureCodes.TransientTimeout));
            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.MapExceptionToSafeFailureCode(new DbUpdateConcurrencyException("concurrency")),
                Is.Not.EqualTo(CarePlanAdjustment.SafeFailureCodes.TransientDatabaseError));
            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.MapExceptionToSafeFailureCode(new DbUpdateConcurrencyException("concurrency")),
                Is.EqualTo(CarePlanAdjustment.SafeFailureCodes.UnexpectedProcessingError));
            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.MapExceptionToSafeFailureCode(new DbUpdateException("db failure")),
                Is.EqualTo(CarePlanAdjustment.SafeFailureCodes.TransientDatabaseError));
            Assert.That(
                SeasonalCarePlanEffectiveAdjustmentProcessor.MapExceptionToSafeFailureCode(new InvalidOperationException("unexpected")),
                Is.EqualTo(CarePlanAdjustment.SafeFailureCodes.UnexpectedProcessingError));
        });
    }

    [Test]
    public void AddInfrastructure_RegistersJob04Services_WithoutConnectingToRedisOrSql()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Server=127.0.0.1,14330;Database=NonExistent;Trusted_Connection=True;TrustServerCertificate=True",
                ["ConnectionStrings:Redis"] = "127.0.0.1:63999",
                ["Jwt:Key"] = "unit-test-signing-key-at-least-32-characters-long"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IHostApplicationLifetime>(new FakeHostApplicationLifetime());
        services.AddSingleton<IPublisher>(new FakePublisher());
        services.AddInfrastructure(configuration);

        using var provider = services.BuildServiceProvider();
        var hostedServices = provider.GetServices<IHostedService>().ToList();

        Assert.That(
            hostedServices.Any(s => s.GetType() == typeof(SeasonalCarePlanEffectiveAdjustmentProcessor)),
            Is.True);

        using var scope = provider.CreateScope();
        var coordinationLock = scope.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCoordinationLock>();
        var cycleExecutor = scope.ServiceProvider.GetRequiredService<ISeasonalCarePlanAdjustmentCycleExecutor>();

        Assert.Multiple(() =>
        {
            Assert.That(coordinationLock, Is.TypeOf<RedisSeasonalCarePlanAdjustmentCoordinationLock>());
            Assert.That(cycleExecutor, Is.TypeOf<SeasonalCarePlanAdjustmentCycleExecutor>());
        });
    }

    private sealed class FakeCoordinationLock(IReadOnlyList<bool> outcomes)
        : ISeasonalCarePlanAdjustmentCoordinationLock
    {
        private int _index;
        public List<TimeSpan> AcquireTtls { get; } = [];
        public int DisposedCount { get; private set; }

        public Task<SeasonalCarePlanAdjustmentLockLease> TryAcquireAsync(TimeSpan ttl, CancellationToken ct)
        {
            AcquireTtls.Add(ttl);
            var idx = _index++;
            var shouldProceed = idx < outcomes.Count && outcomes[idx];
            if (!shouldProceed)
            {
                return Task.FromResult(SeasonalCarePlanAdjustmentLockLease.NotAcquired(() =>
                {
                    DisposedCount++;
                    return ValueTask.CompletedTask;
                }));
            }

            return Task.FromResult(SeasonalCarePlanAdjustmentLockLease.Acquired(() =>
            {
                DisposedCount++;
                return ValueTask.CompletedTask;
            }));
        }
    }

    private sealed class FakeCycleExecutor(IReadOnlyList<Guid> returnedCursors)
        : ISeasonalCarePlanAdjustmentCycleExecutor
    {
        private int _index;
        public List<Guid> CursorInputs { get; } = [];

        public Task<Guid> ExecuteCycleAsync(Guid lastProcessedSeasonId, CancellationToken stoppingToken)
        {
            CursorInputs.Add(lastProcessedSeasonId);
            var idx = _index++;
            var result = idx < returnedCursors.Count ? returnedCursors[idx] : Guid.Empty;
            return Task.FromResult(result);
        }
    }

    private sealed class BudgetYieldingCycleExecutor(Guid cursorToPreserve)
        : ISeasonalCarePlanAdjustmentCycleExecutor, IDisposable
    {
        private readonly SemaphoreSlim _entered = new(0);
        private int _invocation;

        public void Dispose() => _entered.Dispose();

        public List<Guid> CursorInputs { get; } = [];
        public bool FirstTokenCancelledDuringWait { get; private set; }
        public bool ObservedBudgetCancelled { get; private set; }

        public async Task WaitForCycleEnteredAsync(TimeSpan timeout)
        {
            if (!await _entered.WaitAsync(timeout))
            {
                throw new TimeoutException("Timed out waiting for cycle entry.");
            }
        }

        public async Task<Guid> ExecuteCycleAsync(Guid lastProcessedSeasonId, CancellationToken stoppingToken)
        {
            CursorInputs.Add(lastProcessedSeasonId);
            var invocation = Interlocked.Increment(ref _invocation);
            if (invocation > 1)
            {
                return Guid.Empty;
            }

            FirstTokenCancelledDuringWait = stoppingToken.IsCancellationRequested;
            _entered.Release();

            var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = stoppingToken.Register(() =>
            {
                ObservedBudgetCancelled = true;
                tcs.TrySetResult();
            });

            await tcs.Task;
            return cursorToPreserve;
        }
    }

    private sealed class ThrowingThenSuccessCycleExecutor(Exception firstException)
        : ISeasonalCarePlanAdjustmentCycleExecutor
    {
        public int InvocationCount { get; private set; }

        public Task<Guid> ExecuteCycleAsync(Guid lastProcessedSeasonId, CancellationToken stoppingToken)
        {
            InvocationCount++;
            if (InvocationCount == 1)
            {
                throw firstException;
            }

            return Task.FromResult(Guid.Empty);
        }
    }

    private sealed class CapturingLogger<T> : ILogger<T>
    {
        public ConcurrentQueue<(LogLevel Level, string Message)> Entries { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Enqueue((logLevel, formatter(state, exception)));
        }
    }

    private sealed class ControlledTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider, IDisposable
    {
        private readonly object _gate = new();
        private readonly List<ControlledTimer> _timers = [];
        private readonly SemaphoreSlim _timerCreatedSignal = new(0);
        private DateTimeOffset _utcNow = initialUtcNow;

        public List<TimeSpan> RecordedDueTimes { get; } = [];

        public void Dispose() => _timerCreatedSignal.Dispose();

        public override DateTimeOffset GetUtcNow()
        {
            lock (_gate)
            {
                return _utcNow;
            }
        }

        public async Task WaitForDueTimeCountAsync(TimeSpan dueTime, int expectedCount, TimeSpan timeout)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (true)
            {
                lock (_gate)
                {
                    if (RecordedDueTimes.Count(d => d == dueTime) >= expectedCount)
                    {
                        return;
                    }
                }

                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero || !await _timerCreatedSignal.WaitAsync(remaining))
                {
                    throw new TimeoutException($"Timed out waiting for timer dueTime {dueTime} #{expectedCount}.");
                }
            }
        }

        public void Advance(TimeSpan delta)
        {
            List<ControlledTimer> dueTimers;
            lock (_gate)
            {
                _utcNow = _utcNow.Add(delta);
                dueTimers = _timers.Where(t => !t.Disposed && t.FireAtUtc <= _utcNow).ToList();
                foreach (var timer in dueTimers)
                {
                    _timers.Remove(timer);
                }
            }

            foreach (var timer in dueTimers)
            {
                timer.Fire();
            }
        }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            ControlledTimer timer;
            lock (_gate)
            {
                RecordedDueTimes.Add(dueTime);
                timer = new ControlledTimer(callback, state, _utcNow.Add(dueTime), t =>
                {
                    lock (_gate)
                    {
                        _timers.Remove(t);
                    }
                });
                if (dueTime != Timeout.InfiniteTimeSpan)
                {
                    _timers.Add(timer);
                }
            }

            _timerCreatedSignal.Release();
            return timer;
        }

        private sealed class ControlledTimer(
            TimerCallback callback,
            object? state,
            DateTimeOffset fireAtUtc,
            Action<ControlledTimer> onDispose) : ITimer
        {
            public DateTimeOffset FireAtUtc { get; } = fireAtUtc;
            public bool Disposed { get; private set; }

            public bool Change(TimeSpan dueTime, TimeSpan period) => !Disposed;

            public void Fire()
            {
                if (!Disposed)
                {
                    callback(state);
                }
            }

            public void Dispose()
            {
                Disposed = true;
                onDispose(this);
            }

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class FakeConnectionMultiplexer(IDatabase database) : IConnectionMultiplexer
    {
        public string ClientName => string.Empty;
        public string Configuration => string.Empty;
        public int TimeoutMilliseconds => 0;
        public long OperationCount => 0;
        public bool PreserveAsyncOrder { get; set; }
        public bool IsConnected => true;
        public bool IsConnecting => false;
        public bool IncludeDetailInExceptions { get; set; }
        public int StormLogThreshold { get; set; }

        public event EventHandler<RedisErrorEventArgs>? ErrorMessage { add { } remove { } }
        public event EventHandler<ConnectionFailedEventArgs>? ConnectionFailed { add { } remove { } }
        public event EventHandler<InternalErrorEventArgs>? InternalError { add { } remove { } }
        public event EventHandler<ConnectionFailedEventArgs>? ConnectionRestored { add { } remove { } }
        public event EventHandler<EndPointEventArgs>? ConfigurationChanged { add { } remove { } }
        public event EventHandler<EndPointEventArgs>? ConfigurationChangedBroadcast { add { } remove { } }
        public event EventHandler<HashSlotMovedEventArgs>? HashSlotMoved { add { } remove { } }
        public event EventHandler<ServerMaintenanceEvent>? ServerMaintenanceEvent { add { } remove { } }

        public override string ToString() => nameof(FakeConnectionMultiplexer);
        public void RegisterProfiler(Func<ProfilingSession?> profilingSessionProvider) { }
        public ServerCounters GetCounters() => throw new NotSupportedException();
        public EndPoint[] GetEndPoints(bool configuredOnly = false) => throw new NotSupportedException();
        public void Wait(Task task) => throw new NotSupportedException();
        public T Wait<T>(Task<T> task) => throw new NotSupportedException();
        public void WaitAll(params Task[] tasks) => throw new NotSupportedException();
        public int HashSlot(RedisKey key) => 0;
        public IDatabase GetDatabase(int db = -1, object? asyncState = null) => database;
        public IServer GetServer(string host, int port, object? asyncState = null) => throw new NotSupportedException();
        public IServer GetServer(string hostAndPort, object? asyncState = null) => throw new NotSupportedException();
        public IServer GetServer(IPAddress host, int port) => throw new NotSupportedException();
        public IServer GetServer(EndPoint endpoint, object? asyncState = null) => throw new NotSupportedException();
        public IServer[] GetServers() => throw new NotSupportedException();
        public Task<bool> ConfigureAsync(TextWriter? log = null) => throw new NotSupportedException();
        public bool Configure(TextWriter? log = null) => throw new NotSupportedException();
        public string GetStatus() => string.Empty;
        public void GetStatus(TextWriter log) { }
        public void Close(bool allowCommandsToComplete = true) { }
        public Task CloseAsync(bool allowCommandsToComplete = true) => Task.CompletedTask;
        public string? GetStormLog() => null;
        public void ResetStormLog() { }
        public long PublishReconfigure(CommandFlags flags = CommandFlags.None) => 0;
        public Task<long> PublishReconfigureAsync(CommandFlags flags = CommandFlags.None) => Task.FromResult(0L);
        public int GetHashSlot(RedisKey key) => 0;
        public void ExportConfiguration(Stream destination, ExportOptions options = (ExportOptions)(-1)) { }
        public void AddLibraryNameSuffix(string suffix) { }
        public ISubscriber GetSubscriber(object? asyncState = null) => throw new NotSupportedException();
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class RedisDatabaseState
    {
        public string? LastSetKey { get; set; }
        public int LuaReleaseCallCount { get; set; }
    }

    [SuppressMessage("Performance", "CA1852:Seal internal types", Justification = "DispatchProxy requires an unsealed proxy base class.")]
    private class RedisDatabaseProxy : DispatchProxy
    {
        private bool _acquireResult;
        private RedisDatabaseState _state = new();

        public static IDatabase Create(bool acquireResult, out RedisDatabaseState state)
        {
            var proxy = DispatchProxy.Create<IDatabase, RedisDatabaseProxy>();
            var typed = (RedisDatabaseProxy)(object)proxy;
            typed._acquireResult = acquireResult;
            state = typed._state;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod?.Name == nameof(IDatabase.StringSetAsync) && args is { Length: >= 1 } && args[0] is RedisKey key)
            {
                _state.LastSetKey = key.ToString();
                return Task.FromResult(_acquireResult);
            }

            if (targetMethod?.Name == nameof(IDatabase.ScriptEvaluateAsync))
            {
                _state.LuaReleaseCallCount++;
                return Task.FromResult(RedisResult.Create(1));
            }

            throw new NotSupportedException($"Unexpected IDatabase call: {targetMethod?.Name}");
        }
    }

    private sealed class FaultingConnectionMultiplexer : IConnectionMultiplexer
    {
        public string ClientName => string.Empty;
        public string Configuration => string.Empty;
        public int TimeoutMilliseconds => 0;
        public long OperationCount => 0;
        public bool PreserveAsyncOrder { get; set; }
        public bool IsConnected => false;
        public bool IsConnecting => false;
        public bool IncludeDetailInExceptions { get; set; }
        public int StormLogThreshold { get; set; }

        public event EventHandler<RedisErrorEventArgs>? ErrorMessage { add { } remove { } }
        public event EventHandler<ConnectionFailedEventArgs>? ConnectionFailed { add { } remove { } }
        public event EventHandler<InternalErrorEventArgs>? InternalError { add { } remove { } }
        public event EventHandler<ConnectionFailedEventArgs>? ConnectionRestored { add { } remove { } }
        public event EventHandler<EndPointEventArgs>? ConfigurationChanged { add { } remove { } }
        public event EventHandler<EndPointEventArgs>? ConfigurationChangedBroadcast { add { } remove { } }
        public event EventHandler<HashSlotMovedEventArgs>? HashSlotMoved { add { } remove { } }
        public event EventHandler<ServerMaintenanceEvent>? ServerMaintenanceEvent { add { } remove { } }

        public override string ToString() => nameof(FaultingConnectionMultiplexer);

        public void RegisterProfiler(Func<ProfilingSession?> profilingSessionProvider) { }
        public ServerCounters GetCounters() => throw new NotSupportedException();
        public EndPoint[] GetEndPoints(bool configuredOnly = false) => throw new NotSupportedException();
        public void Wait(Task task) => throw new NotSupportedException();
        public T Wait<T>(Task<T> task) => throw new NotSupportedException();
        public void WaitAll(params Task[] tasks) => throw new NotSupportedException();
        public int HashSlot(RedisKey key) => 0;
        public IDatabase GetDatabase(int db = -1, object? asyncState = null) =>
            throw new RedisConnectionException(ConnectionFailureType.UnableToConnect, "FaultingMultiplexerSecret");
        public IServer GetServer(string host, int port, object? asyncState = null) => throw new NotSupportedException();
        public IServer GetServer(string hostAndPort, object? asyncState = null) => throw new NotSupportedException();
        public IServer GetServer(IPAddress host, int port) => throw new NotSupportedException();
        public IServer GetServer(EndPoint endpoint, object? asyncState = null) => throw new NotSupportedException();
        public IServer[] GetServers() => throw new NotSupportedException();
        public Task<bool> ConfigureAsync(TextWriter? log = null) => throw new NotSupportedException();
        public bool Configure(TextWriter? log = null) => throw new NotSupportedException();
        public string GetStatus() => string.Empty;
        public void GetStatus(TextWriter log) { }
        public void Close(bool allowCommandsToComplete = true) { }
        public Task CloseAsync(bool allowCommandsToComplete = true) => Task.CompletedTask;
        public string? GetStormLog() => null;
        public void ResetStormLog() { }
        public long PublishReconfigure(CommandFlags flags = CommandFlags.None) => 0;
        public Task<long> PublishReconfigureAsync(CommandFlags flags = CommandFlags.None) => Task.FromResult(0L);
        public int GetHashSlot(RedisKey key) => 0;
        public void ExportConfiguration(Stream destination, ExportOptions options = (ExportOptions)(-1)) { }
        public void AddLibraryNameSuffix(string suffix) { }
        public ISubscriber GetSubscriber(object? asyncState = null) => throw new NotSupportedException();
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class FakeHostApplicationLifetime : IHostApplicationLifetime
    {
        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => CancellationToken.None;
        public CancellationToken ApplicationStopped => CancellationToken.None;
        public void StopApplication() { }
    }

    private sealed class FakePublisher : IPublisher
    {
        public Task Publish(object notification, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task Publish<TNotification>(TNotification notification, CancellationToken cancellationToken = default)
            where TNotification : INotification => Task.CompletedTask;
    }
}
