using System.Threading.Channels;
using HQSCare.Infrastructure.BackgroundJobs;
using HQSCare.Infrastructure.Options;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.BackgroundJobs;

[TestFixture]
public sealed class ReminderHostedCoordinationTests
{
    [TestCase(nameof(CareDueReminderJob))]
    [TestCase(nameof(StageReviewReminderJob))]
    [TestCase(nameof(MonitorMandatoryProtocolDeadlinesJob))]
    public async Task HostedJob_WhenLockIsUnavailableAndCycleFails_KeepsCursorAndWaitsOnTheExpectedSchedule(string jobName)
    {
        var cursors = new List<Guid>();
        var partialCursor = Guid.NewGuid();
        var lag = new CoordinationScenario(cursors, partialCursor);
        var logs = new RecordingLogger<CareDueReminderJob>();
        var stageLogs = new RecordingLogger<StageReviewReminderJob>();
        var mandatoryLogs = new RecordingLogger<MonitorMandatoryProtocolDeadlinesJob>();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 25, 0, 0, 0, TimeSpan.Zero));
        var delays = Channel.CreateUnbounded<TimeSpan>();
        var observableClock = new ObservableTimeProvider(clock, delay => delays.Writer.TryWrite(delay));
        var options = Microsoft.Extensions.Options.Options.Create(new ReminderJobsOptions());
        var scopes = new RecordingServiceScopeFactory(_ => new TestServiceProvider(new Dictionary<Type, object>
        {
            [typeof(ICareDueReminderCycleExecutor)] = lag,
            [typeof(IStageReviewReminderCycleExecutor)] = lag,
            [typeof(IMandatoryProtocolComplianceCycleExecutor)] = lag
        }));

        using BackgroundService job = jobName switch
        {
            nameof(CareDueReminderJob) => new CareDueReminderJob(scopes, lag, observableClock, options, logs, () => false),
            nameof(StageReviewReminderJob) => new StageReviewReminderJob(scopes, lag, observableClock, options, stageLogs, () => false),
            nameof(MonitorMandatoryProtocolDeadlinesJob) => new MonitorMandatoryProtocolDeadlinesJob(scopes, lag, observableClock, options, mandatoryLogs, () => false),
            _ => throw new ArgumentOutOfRangeException(nameof(jobName))
        };

        await job.StartAsync(CancellationToken.None);
        try
        {
            var skippedDelay = await NextDelayAsync();
            Assert.That(skippedDelay, Is.EqualTo(TimeSpan.FromHours(22)));
            Assert.That(scopes.CreateScopeCallCount, Is.Zero);
            clock.Advance(skippedDelay);

            var continuationDelay = await NextDelayAsync();
            Assert.That(continuationDelay, Is.EqualTo(options.Value.ContinuationDelay));
            clock.Advance(continuationDelay);

            var retryDelay = await NextDelayAsync();
            Assert.That(retryDelay, Is.EqualTo(options.Value.RetryBackoff));
            clock.Advance(retryDelay);

            var regularDelay = await NextDelayAsync();
            Assert.That(regularDelay, Is.EqualTo(TimeSpan.FromDays(1) - continuationDelay - retryDelay));
        }
        finally
        {
            using var stopTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await job.StopAsync(stopTimeout.Token);
        }

        var errors = logs.Entries.Concat(stageLogs.Entries).Concat(mandatoryLogs.Entries).ToList();
        Assert.Multiple(() =>
        {
            Assert.That(cursors, Is.EqualTo(new[] { Guid.Empty, partialCursor, partialCursor }));
            Assert.That(scopes.CreateScopeCallCount, Is.EqualTo(3));
            Assert.That(scopes.DisposedScopeCount, Is.EqualTo(3));
            Assert.That(lag.ReleasedLeases, Is.EqualTo(3));
            Assert.That(lag.LockAttempts, Is.EqualTo(4));
            Assert.That(job.ExecuteTask!.IsCompletedSuccessfully, Is.True);
            Assert.That(errors, Has.Count.EqualTo(1));
            Assert.That(errors.Select(entry => entry.Level), Is.EqualTo(new[] { LogLevel.Error }));
            Assert.That(errors.Select(entry => entry.FormattedMessage),
                Is.EqualTo(new[] { jobName + " cycle failed. ErrorCode=TransientTimeout" }));
            Assert.That(errors.Select(entry => entry.Exception), Is.All.Null);
        });

        async Task<TimeSpan> NextDelayAsync() =>
            await delays.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
    }

    private sealed class CoordinationScenario(List<Guid> cursors, Guid partialCursor)
        : ICareDueReminderCoordinationLock, IStageReviewReminderCoordinationLock,
            IMandatoryProtocolComplianceCoordinationLock, ICareDueReminderCycleExecutor,
            IStageReviewReminderCycleExecutor, IMandatoryProtocolComplianceCycleExecutor
    {
        public int ReleasedLeases { get; private set; }
        public int LockAttempts { get; private set; }

        public ValueTask<CoordinationLockLease> TryAcquireAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LockAttempts++;
            return ValueTask.FromResult(LockAttempts == 1
                ? CoordinationLockLease.NotAcquired()
                : CoordinationLockLease.Acquired(ReleaseAsync));
        }

        public Task<ReminderCycleResult> ExecuteCycleAsync(Guid lastProcessedId, CancellationToken stoppingToken)
        {
            stoppingToken.ThrowIfCancellationRequested();
            cursors.Add(lastProcessedId);
            return cursors.Count switch
            {
                1 => Task.FromResult(new ReminderCycleResult(partialCursor, true, 1, 1, 0, 0, 0, 0)),
                2 => Task.FromException<ReminderCycleResult>(new TimeoutException("Test executor timeout.")),
                _ => Task.FromResult(new ReminderCycleResult(Guid.Empty, false, 0, 0, 0, 0, 0, 0))
            };
        }

        private ValueTask ReleaseAsync()
        {
            ReleasedLeases++;
            return ValueTask.CompletedTask;
        }
    }
}
