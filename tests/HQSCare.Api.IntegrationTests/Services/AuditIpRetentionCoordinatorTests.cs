using HQSCare.Application.Common.Interfaces;
using HQSCare.Infrastructure.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Services;

[TestFixture]
public sealed class AuditIpRetentionCoordinatorTests
{
    [TestCase(0)]
    [TestCase(1)]
    [TestCase(500)]
    public async Task EnsureStartupAsync_WhenUpdateCountIsNotProofOfDrain_UsesFinalExists(int affected)
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 6, 0, 0, 0, TimeSpan.Zero));
        var store = new RetentionStore(clock, affected, [true, false]);
        var coordinator = CreateCoordinator(store, clock);

        await coordinator.EnsureStartupAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(store.UpdateCalls, Is.EqualTo(2));
            Assert.That(store.ExistsCalls, Is.EqualTo(2));
            Assert.That(store.LastExistsCutoff, Is.EqualTo(clock.GetUtcNow().AddDays(-30)));
            Assert.That(store.LastExistsCutoff, Is.GreaterThan(store.LastUpdateCutoff));
        });
    }

    [Test]
    public async Task RunPeriodicAsync_WhenBacklogRemains_StopsAfterTwentyBatches()
    {
        var clock = new FakeTimeProvider();
        var store = new RetentionStore(clock, 500, []);
        var coordinator = CreateCoordinator(store, clock);

        var drained = await coordinator.RunPeriodicAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(drained, Is.False);
            Assert.That(store.UpdateCalls, Is.EqualTo(20));
            Assert.That(store.ExistsCalls, Is.EqualTo(20));
        });
    }

    [TestCase(true, 120)]
    [TestCase(false, 30)]
    public void RunCycleAsync_WhenBudgetExpires_CancelsStoreAndFails(bool startup, int seconds)
    {
        var clock = new FakeTimeProvider();
        var store = new RetentionStore(clock, 0, []) { DeadlineAdvance = TimeSpan.FromSeconds(seconds) };
        var coordinator = CreateCoordinator(store, clock);

        Assert.ThrowsAsync<TimeoutException>(async () =>
        {
            if (startup)
            {
                await coordinator.EnsureStartupAsync(CancellationToken.None);
            }
            else
            {
                await coordinator.RunPeriodicAsync(CancellationToken.None);
            }
        });
        Assert.That(store.ObservedCancellation, Is.True);
    }

    [Test]
    public void EnsureStartupAsync_WhenStoreFails_DoesNotExposeProviderMessage()
    {
        var clock = new FakeTimeProvider();
        var store = new RetentionStore(clock, 0, []) { Fail = true };
        var coordinator = CreateCoordinator(store, clock);

        var error = Assert.ThrowsAsync<InvalidOperationException>(
            async () => await coordinator.EnsureStartupAsync(CancellationToken.None));

        Assert.Multiple(() =>
        {
            Assert.That(error!.Message, Does.Not.Contain("provider-private-payload"));
            Assert.That(error.InnerException, Is.Null);
        });
    }

    [Test]
    public void RunPeriodicAsync_WhenFinalExistsReachesDeadline_DoesNotReportSuccess()
    {
        var clock = new FakeTimeProvider();
        var store = new RetentionStore(clock, 0, [false]) { AdvanceOnExists = TimeSpan.FromSeconds(30) };
        var coordinator = CreateCoordinator(store, clock);

        Assert.ThrowsAsync<TimeoutException>(
            async () => await coordinator.RunPeriodicAsync(CancellationToken.None));
    }

    [Test]
    public void EnsureStartupAsync_WhenAlreadyCancelled_DoesNotAccessStore()
    {
        var clock = new FakeTimeProvider();
        var store = new RetentionStore(clock, 0, []);
        var coordinator = CreateCoordinator(store, clock);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.ThrowsAsync<OperationCanceledException>(
            async () => await coordinator.EnsureStartupAsync(cancellation.Token));
        Assert.That(store.UpdateCalls, Is.Zero);
    }

    private static AuditIpRetentionCoordinator CreateCoordinator(IAuditIpRetentionStore store, TimeProvider clock)
        => new(store, clock, NullLogger<AuditIpRetentionCoordinator>.Instance);

    private sealed class RetentionStore(FakeTimeProvider clock, int affected, bool[] backlogs) : IAuditIpRetentionStore
    {
        public int UpdateCalls { get; private set; }
        public int ExistsCalls { get; private set; }
        public DateTimeOffset LastUpdateCutoff { get; private set; }
        public DateTimeOffset LastExistsCutoff { get; private set; }
        public TimeSpan? DeadlineAdvance { get; init; }
        public TimeSpan? AdvanceOnExists { get; init; }
        public bool ObservedCancellation { get; private set; }
        public bool Fail { get; init; }

        public Task<int> ClearExpiredBatchAsync(DateTimeOffset cutoffUtc, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            UpdateCalls++;
            LastUpdateCutoff = cutoffUtc;
            if (Fail)
            {
                throw new InvalidOperationException("provider-private-payload");
            }

            clock.Advance(DeadlineAdvance ?? TimeSpan.FromMilliseconds(1));
            ObservedCancellation = ct.IsCancellationRequested;
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(affected);
        }

        public Task<bool> HasExpiredAsync(DateTimeOffset cutoffUtc, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            LastExistsCutoff = cutoffUtc;
            if (AdvanceOnExists.HasValue)
            {
                clock.Advance(AdvanceOnExists.Value);
            }

            var backlog = ExistsCalls >= backlogs.Length || backlogs[ExistsCalls];
            ExistsCalls++;
            return Task.FromResult(backlog);
        }
    }
}
