using HQSCare.Application.Common.Interfaces;
using HQSCare.Infrastructure.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Services;

[TestFixture]
public sealed class AuditIpRetentionWorkerTests
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task ExecuteAsync_WhenBacklogOrFailureOccurs_StopsApplication(bool fail)
    {
        var clock = new FakeTimeProvider();
        var lifetime = new ApplicationLifetime();
        var store = new RetentionStore(fail);
        var services = new ServiceCollection();
        services.AddSingleton<IAuditIpRetentionStore>(store);
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton<Microsoft.Extensions.Logging.ILogger<AuditIpRetentionCoordinator>>(
            NullLogger<AuditIpRetentionCoordinator>.Instance);
        services.AddScoped<AuditIpRetentionCoordinator>();
        await using var provider = services.BuildServiceProvider();
        using var worker = new AuditIpRetentionWorker(
            provider.GetRequiredService<IServiceScopeFactory>(), clock, lifetime,
            NullLogger<AuditIpRetentionWorker>.Instance);

        await worker.StartAsync(CancellationToken.None);
        await lifetime.Stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await worker.StopAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(lifetime.StopCalls, Is.EqualTo(1));
            Assert.That(store.UpdateCalls, Is.EqualTo(fail ? 1 : 20));
        });
    }

    [Test]
    public async Task ExecuteAsync_WhenHealthy_ExecutesImmediateStartupThenWaitsFiveMinuteCadence()
    {
        var clock = new SynchronizedClock(new DateTimeOffset(2026, 11, 7, 0, 0, 0, TimeSpan.Zero));
        var lifetime = new ApplicationLifetime();
        var store = new ConfigurableRetentionStore();
        var services = new ServiceCollection();
        services.AddSingleton<IAuditIpRetentionStore>(store);
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton<Microsoft.Extensions.Logging.ILogger<AuditIpRetentionCoordinator>>(
            NullLogger<AuditIpRetentionCoordinator>.Instance);
        services.AddScoped<AuditIpRetentionCoordinator>();
        await using var provider = services.BuildServiceProvider();
        using var worker = new AuditIpRetentionWorker(
            provider.GetRequiredService<IServiceScopeFactory>(), clock, lifetime,
            NullLogger<AuditIpRetentionWorker>.Instance);

        await worker.StartAsync(CancellationToken.None);
        await store.WaitForCycleAsync(1);

        Assert.Multiple(() =>
        {
            Assert.That(store.CompletedCycles, Is.EqualTo(1), "First cycle must execute immediately upon startup.");
            Assert.That(lifetime.StopCalls, Is.Zero, "Healthy cycle must not stop application.");
        });

        // Barrier: ensure the 5-minute cadence timer is registered before advancing fake time
        var firstDelay = await clock.WaitForCadenceTimerRegistrationAsync(1);
        Assert.That(firstDelay, Is.EqualTo(TimeSpan.FromMinutes(5)), "Cadence delay must be 5 minutes.");

        // Advance by 4 minutes (< 5 min cadence) - no cycle should run
        clock.Advance(TimeSpan.FromMinutes(4));
        Assert.That(store.CompletedCycles, Is.EqualTo(1), "No new maintenance cycle must run before 5-minute interval.");

        // Advance by 1 minute (total 5 minutes) - second cycle executes
        clock.Advance(TimeSpan.FromMinutes(1));
        await store.WaitForCycleAsync(2);

        Assert.Multiple(() =>
        {
            Assert.That(store.CompletedCycles, Is.EqualTo(2), "Second cycle must execute after 5-minute interval.");
            Assert.That(lifetime.StopCalls, Is.Zero, "Healthy recurring cycle must not stop application.");
        });

        // Barrier: ensure the recurring timer is registered before normal shutdown
        await clock.WaitForCadenceTimerRegistrationAsync(2);

        // Normal shutdown
        await worker.StopAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(lifetime.StopCalls, Is.Zero, "Normal shutdown must not trigger StopApplication false positive.");
            Assert.That(store.CompletedCycles, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task ExecuteAsync_WhenShutdownRequestedDuringDelay_CancelsGracefullyWithoutStoppingApplication()
    {
        var clock = new SynchronizedClock(new DateTimeOffset(2026, 11, 7, 0, 0, 0, TimeSpan.Zero));
        var lifetime = new ApplicationLifetime();
        var store = new ConfigurableRetentionStore();
        var services = new ServiceCollection();
        services.AddSingleton<IAuditIpRetentionStore>(store);
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton<Microsoft.Extensions.Logging.ILogger<AuditIpRetentionCoordinator>>(
            NullLogger<AuditIpRetentionCoordinator>.Instance);
        services.AddScoped<AuditIpRetentionCoordinator>();
        await using var provider = services.BuildServiceProvider();
        using var worker = new AuditIpRetentionWorker(
            provider.GetRequiredService<IServiceScopeFactory>(), clock, lifetime,
            NullLogger<AuditIpRetentionWorker>.Instance);

        await worker.StartAsync(CancellationToken.None);
        await store.WaitForCycleAsync(1);

        // Barrier: wait until 5-minute timer delay is actively registered before triggering shutdown
        var delay = await clock.WaitForCadenceTimerRegistrationAsync(1);
        Assert.That(delay, Is.EqualTo(TimeSpan.FromMinutes(5)), "Cadence delay must be actively pending.");

        // Cancel during pending delay
        await worker.StopAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(lifetime.StopCalls, Is.Zero, "Shutdown during delay must not call StopApplication.");
            Assert.That(store.CompletedCycles, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task ExecuteAsync_WhenShutdownRequestedWhileStoreActive_CancelsPendingStoreWithoutStoppingApplication()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 7, 0, 0, 0, TimeSpan.Zero));
        var lifetime = new ApplicationLifetime();
        var store = new ConfigurableRetentionStore { PauseInStore = true };
        var services = new ServiceCollection();
        services.AddSingleton<IAuditIpRetentionStore>(store);
        services.AddSingleton<TimeProvider>(clock);
        services.AddSingleton<Microsoft.Extensions.Logging.ILogger<AuditIpRetentionCoordinator>>(
            NullLogger<AuditIpRetentionCoordinator>.Instance);
        services.AddScoped<AuditIpRetentionCoordinator>();
        await using var provider = services.BuildServiceProvider();
        using var worker = new AuditIpRetentionWorker(
            provider.GetRequiredService<IServiceScopeFactory>(), clock, lifetime,
            NullLogger<AuditIpRetentionWorker>.Instance);

        var startTask = worker.StartAsync(CancellationToken.None);
        await store.WaitForStoreEnteredAsync();

        // Stop worker while store is running
        await worker.StopAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(store.ObservedCancellationInStore, Is.True, "Store must observe cancellation signal.");
            Assert.That(lifetime.StopCalls, Is.Zero, "Cancellation during active store must not trigger StopApplication.");
        });
    }

    private sealed class ConfigurableRetentionStore : IAuditIpRetentionStore
    {
        private readonly object _lock = new();
        private readonly List<TaskCompletionSource<bool>> _cycleCompletions = [];
        private readonly TaskCompletionSource<bool> _storeEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int CompletedCycles { get; private set; }
        public bool PauseInStore { get; init; }
        public bool ObservedCancellationInStore { get; private set; }

        public async Task WaitForCycleAsync(int targetCycle)
        {
            TaskCompletionSource<bool> tcs;
            lock (_lock)
            {
                if (CompletedCycles >= targetCycle)
                {
                    return;
                }

                while (_cycleCompletions.Count < targetCycle)
                {
                    _cycleCompletions.Add(new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously));
                }

                tcs = _cycleCompletions[targetCycle - 1];
            }

            await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }

        public async Task WaitForStoreEnteredAsync()
        {
            await _storeEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }

        public async Task<int> ClearExpiredBatchAsync(DateTimeOffset cutoffUtc, CancellationToken ct)
        {
            _storeEntered.TrySetResult(true);

            if (PauseInStore)
            {
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                }
                catch (OperationCanceledException)
                {
                    ObservedCancellationInStore = true;
                    throw;
                }
            }

            ct.ThrowIfCancellationRequested();
            return 0;
        }

        public Task<bool> HasExpiredAsync(DateTimeOffset cutoffUtc, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            lock (_lock)
            {
                CompletedCycles++;
                if (CompletedCycles <= _cycleCompletions.Count)
                {
                    _cycleCompletions[CompletedCycles - 1].TrySetResult(true);
                }
            }

            return Task.FromResult(false);
        }
    }

    private sealed class RetentionStore(bool fail) : IAuditIpRetentionStore
    {
        public int UpdateCalls { get; private set; }

        public Task<int> ClearExpiredBatchAsync(DateTimeOffset cutoffUtc, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            UpdateCalls++;
            return fail
                ? Task.FromException<int>(new InvalidOperationException("provider-private-payload"))
                : Task.FromResult(500);
        }

        public Task<bool> HasExpiredAsync(DateTimeOffset cutoffUtc, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(true);
        }
    }

    private sealed class ApplicationLifetime : IHostApplicationLifetime
    {
        public TaskCompletionSource Stopped { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int StopCalls { get; private set; }
        public CancellationToken ApplicationStarted => CancellationToken.None;
        public CancellationToken ApplicationStopping => CancellationToken.None;
        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication()
        {
            StopCalls++;
            Stopped.TrySetResult();
        }
    }

    private sealed class SynchronizedClock(DateTimeOffset start) : FakeTimeProvider(start)
    {
        private readonly object _lock = new();
        private readonly List<TaskCompletionSource<TimeSpan>> _cadenceTimerRegistrations = [];
        private int _cadenceTimersCreated;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            if (dueTime == TimeSpan.FromMinutes(5))
            {
                lock (_lock)
                {
                    _cadenceTimersCreated++;
                    while (_cadenceTimerRegistrations.Count < _cadenceTimersCreated)
                    {
                        _cadenceTimerRegistrations.Add(new TaskCompletionSource<TimeSpan>(TaskCreationOptions.RunContinuationsAsynchronously));
                    }

                    _cadenceTimerRegistrations[_cadenceTimersCreated - 1].TrySetResult(dueTime);
                }
            }

            return timer;
        }

        public async Task<TimeSpan> WaitForCadenceTimerRegistrationAsync(int targetIndex = 1)
        {
            TaskCompletionSource<TimeSpan> tcs;
            lock (_lock)
            {
                while (_cadenceTimerRegistrations.Count < targetIndex)
                {
                    _cadenceTimerRegistrations.Add(new TaskCompletionSource<TimeSpan>(TaskCreationOptions.RunContinuationsAsynchronously));
                }

                tcs = _cadenceTimerRegistrations[targetIndex - 1];
            }

            return await tcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }
}
