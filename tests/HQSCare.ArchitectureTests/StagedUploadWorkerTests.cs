using HQSCare.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public sealed class StagedUploadWorkerTests
{
    [TestCase(false)]
    [TestCase(true)]
    public async Task Worker_ConfigurationControlsPollingAndCancellation(bool enabled)
    {
        var cycle = new ControlledCycle();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IStagedUploadMaintenance>(cycle);
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ContractStorage:MaintenanceEnabled"] = enabled.ToString(),
            ["ContractStorage:MaintenanceIntervalSeconds"] = "1"
        }).Build());
        await using var provider = services.BuildServiceProvider();
        var type = typeof(HQSCare.Infrastructure.AssemblyMarker).Assembly.GetType("HQSCare.Infrastructure.Storage.StagedUploadMaintenanceWorker", true)!;
        using var worker = (BackgroundService)ActivatorUtilities.CreateInstance(provider, type);
        await worker.StartAsync(CancellationToken.None);
        if (enabled)
        {
            await cycle.SecondCycle.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.That(cycle.Calls, Is.GreaterThanOrEqualTo(2));
        }
        await worker.StopAsync(CancellationToken.None);
        if (!enabled) { Assert.That(cycle.Calls, Is.Zero); }
        Assert.That(cycle.MaximumActive, Is.LessThanOrEqualTo(1));
    }

    private sealed class ControlledCycle : IStagedUploadMaintenance
    {
        public int Calls { get; private set; }
        public int MaximumActive { get; private set; }
        private int _active;
        public TaskCompletionSource SecondCycle { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<StagedUploadMaintenanceResult> RunCycleAsync(CancellationToken ct)
        {
            MaximumActive = Math.Max(MaximumActive, Interlocked.Increment(ref _active));
            try
            {
                Calls++;
                if (Calls == 1) { throw new IOException("Injected first cycle failure."); }
                SecondCycle.TrySetResult();
                return Task.FromResult(new StagedUploadMaintenanceResult(0, 0, 0));
            }
            finally { Interlocked.Decrement(ref _active); }
        }
    }
}
