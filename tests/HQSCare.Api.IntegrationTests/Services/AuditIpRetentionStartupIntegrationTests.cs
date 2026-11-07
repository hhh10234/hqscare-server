using System.Net;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Infrastructure.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Services;

[TestFixture]
public sealed class AuditIpRetentionStartupIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;

    [SetUp]
    public void SetUp()
    {
        _factory = new CustomWebApplicationFactory();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        await _factory.DisposeAsync();
    }

    [Test]
    public void ServiceProvider_ResolvesCoordinatorAndHostedWorker()
    {
        using var scope = _factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetService<IAuditIpRetentionStore>();
        Assert.That(store, Is.Not.Null);

        var coordinator = scope.ServiceProvider.GetService<AuditIpRetentionCoordinator>();
        Assert.That(coordinator, Is.Not.Null);

        var hostedServices = _factory.Services.GetServices<IHostedService>();
        var worker = hostedServices.OfType<AuditIpRetentionWorker>().SingleOrDefault();
        Assert.That(worker, Is.Not.Null);
    }

    [Test]
    public void Startup_WhenRetentionBacklogFails_HostBarrierBlocksReadiness()
    {
        var failingStore = new FailingStartupStore();
        using var customFactory = new TestStartupBarrierFactory(failingStore);

        // When host starts, EnsureStartupAsync runs before app.RunAsync() in Program.cs.
        // A failure in ClearExpiredBatchAsync must terminate host startup and block HTTP readiness.
        var ex = Assert.Catch(() =>
        {
            using var client = customFactory.CreateClient();
        });

        Assert.Multiple(() =>
        {
            Assert.That(ex, Is.Not.Null, "Host startup must throw when retention barrier fails.");
            Assert.That(failingStore.Called, Is.True, "Startup barrier store must have been called during host startup.");
        });
    }

    [Test]
    public async Task Startup_HostBarrier_DrainsExpiredRowsBeforeHttpReady()
    {
        var spyStore = new SpyStartupBarrierStore();
        using var customFactory = new TestStartupBarrierFactory(spyStore);

        // Accessing CreateClient boots the host via WebApplicationFactory.
        using var client = customFactory.CreateClient();

        Assert.Multiple(() =>
        {
            Assert.That(spyStore.DrainedBeforeHttpReady, Is.True, "EnsureStartupAsync must have executed before HTTP readiness.");
            Assert.That(spyStore.DrainCallCount, Is.GreaterThanOrEqualTo(1), "Backlog drain must have run during host startup.");
        });

        spyStore.FirstHttpRequestReceived = true;
        var response = await client.GetAsync("/openapi/v1.json");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public void Startup_WhenRetentionCancelledOrDeadlineExceeded_HostBarrierBlocksReadiness()
    {
        var timeoutStore = new TimeoutStartupStore();
        using var customFactory = new TestStartupBarrierFactory(timeoutStore);

        var ex = Assert.Catch(() =>
        {
            using var client = customFactory.CreateClient();
        });

        Assert.Multiple(() =>
        {
            Assert.That(ex, Is.Not.Null, "Host startup must abort when retention deadline/cancellation triggers.");
            Assert.That(timeoutStore.Called, Is.True);
        });
    }

    [Test]
    public async Task Startup_HoldReleaseBarrier_BlocksReadinessUntilStartupDrainReleased()
    {
        var holdingStore = new HoldingStartupBarrierStore();
        using var customFactory = new TestStartupBarrierFactory(holdingStore);

        // Start host creation asynchronously in background task
        var createClientTask = Task.Run(() => customFactory.CreateClient());

        // Wait until startup drain has officially started inside EnsureStartupAsync
        var drainStarted = await holdingStore.WaitForDrainStartedAsync(TimeSpan.FromSeconds(5));
        Assert.That(drainStarted, Is.True, "EnsureStartupAsync must enter the startup drain loop.");

        // While drain is held, CreateClient cannot complete because host startup is blocked
        Assert.That(createClientTask.IsCompleted, Is.False, "Host startup and CreateClient must be blocked while startup drain is held.");

        // Release the barrier
        holdingStore.ReleaseDrain();

        // Now host startup completes and client is ready
        using var client = await createClientTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(client, Is.Not.Null);

        var response = await client.GetAsync("/openapi/v1.json");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Startup_RestoreSimulation_GatePurgesBacklogBeforeHttpTrafficAllowed()
    {
        var restoreStore = new RestoreSimulationStartupStore();
        using var customFactory = new TestStartupBarrierFactory(restoreStore);

        using var client = customFactory.CreateClient();

        Assert.Multiple(() =>
        {
            Assert.That(restoreStore.RestoredBacklogDrainedBeforeHttp, Is.True, "Restored backlog must be purged before any HTTP traffic is served.");
            Assert.That(restoreStore.TotalPurgedRows, Is.EqualTo(120), "All restored expired rows must be drained.");
        });

        restoreStore.ReadyForHttp = true;
        var response = await client.GetAsync("/openapi/v1.json");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    private sealed class TestStartupBarrierFactory(IAuditIpRetentionStore? customStore = null)
        : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services =>
            {
                // Remove background hosted worker to isolate startup barrier from concurrent execution
                var workerDescriptors = services.Where(d => d.ServiceType == typeof(IHostedService) && d.ImplementationType == typeof(AuditIpRetentionWorker)).ToList();
                foreach (var d in workerDescriptors)
                {
                    services.Remove(d);
                }

                if (customStore != null)
                {
                    services.RemoveAll<IAuditIpRetentionStore>();
                    services.AddSingleton<IAuditIpRetentionStore>(customStore);
                }
            });
        }
    }

    private sealed class HoldingStartupBarrierStore : IAuditIpRetentionStore
    {
        private readonly TaskCompletionSource<bool> _drainStartedTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<bool> _releaseDrainTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _callCount;

        public Task<bool> WaitForDrainStartedAsync(TimeSpan timeout) =>
            _drainStartedTcs.Task.WaitAsync(timeout);

        public void ReleaseDrain() => _releaseDrainTcs.TrySetResult(true);

        public async Task<int> ClearExpiredBatchAsync(DateTimeOffset cutoffUtc, CancellationToken ct)
        {
            _callCount++;
            _drainStartedTcs.TrySetResult(true);
            await _releaseDrainTcs.Task.WaitAsync(ct);
            return 5;
        }

        public Task<bool> HasExpiredAsync(DateTimeOffset cutoffUtc, CancellationToken ct)
        {
            return Task.FromResult(_callCount == 0);
        }
    }

    private sealed class FailingStartupStore : IAuditIpRetentionStore
    {
        public bool Called { get; private set; }

        public Task<int> ClearExpiredBatchAsync(DateTimeOffset cutoffUtc, CancellationToken ct)
        {
            Called = true;
            throw new InvalidOperationException("Simulated SQL failure during startup retention barrier.");
        }

        public Task<bool> HasExpiredAsync(DateTimeOffset cutoffUtc, CancellationToken ct) => Task.FromResult(true);
    }

    private sealed class TimeoutStartupStore : IAuditIpRetentionStore
    {
        public bool Called { get; private set; }

        public Task<int> ClearExpiredBatchAsync(DateTimeOffset cutoffUtc, CancellationToken ct)
        {
            Called = true;
            throw new OperationCanceledException("Simulated startup timeout deadline exceeded.");
        }

        public Task<bool> HasExpiredAsync(DateTimeOffset cutoffUtc, CancellationToken ct) => Task.FromResult(true);
    }

    private sealed class SpyStartupBarrierStore : IAuditIpRetentionStore
    {
        public bool DrainedBeforeHttpReady { get; private set; }
        public int DrainCallCount { get; private set; }
        public bool FirstHttpRequestReceived { get; set; }

        public Task<int> ClearExpiredBatchAsync(DateTimeOffset cutoffUtc, CancellationToken ct)
        {
            DrainCallCount++;
            if (!FirstHttpRequestReceived)
            {
                DrainedBeforeHttpReady = true;
            }

            return Task.FromResult(5);
        }

        public Task<bool> HasExpiredAsync(DateTimeOffset cutoffUtc, CancellationToken ct)
        {
            return Task.FromResult(DrainCallCount == 0);
        }
    }

    private sealed class RestoreSimulationStartupStore : IAuditIpRetentionStore
    {
        public bool RestoredBacklogDrainedBeforeHttp { get; private set; }
        public int TotalPurgedRows { get; private set; }
        public bool ReadyForHttp { get; set; }

        public Task<int> ClearExpiredBatchAsync(DateTimeOffset cutoffUtc, CancellationToken ct)
        {
            if (!ReadyForHttp)
            {
                RestoredBacklogDrainedBeforeHttp = true;
                TotalPurgedRows += 120;
            }

            return Task.FromResult(120);
        }

        public Task<bool> HasExpiredAsync(DateTimeOffset cutoffUtc, CancellationToken ct)
        {
            return Task.FromResult(TotalPurgedRows == 0);
        }
    }
}


