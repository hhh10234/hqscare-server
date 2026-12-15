using HQSCare.Application.Common.Behaviours;
using HQSCare.Application.Common.Options;
using HQSCare.Domain.Common;
using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Common;

[TestFixture]
public class PerformanceBehaviourTests
{
    public sealed record SampleRequest(string Name) : IRequest<Result>;

    private sealed class LogEntry
    {
        public LogLevel LogLevel { get; init; }
        public string Message { get; init; } = string.Empty;
    }

    private sealed class TestLogger<T> : ILogger<T>
    {
        public List<LogEntry> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add(new LogEntry
            {
                LogLevel = logLevel,
                Message = formatter(state, exception),
            });
        }
    }

    [Test]
    public async Task Handle_WhenElapsedExceedsCustomThreshold_LogsWarning()
    {
        // Arrange: threshold = 100ms (different from 500)
        var logger = new TestLogger<PerformanceBehaviour<SampleRequest, Result>>();
        var options = Options.Create(new RequestLoggingOptions { SlowRequestThresholdMilliseconds = 100 });
        var timeProvider = new FakeTimeProvider();
        var behaviour = new PerformanceBehaviour<SampleRequest, Result>(logger, options, timeProvider);

        var request = new SampleRequest("TestRequest");
        RequestHandlerDelegate<Result> next = () =>
        {
            timeProvider.Advance(TimeSpan.FromMilliseconds(150));
            return Task.FromResult(Result.Success());
        };

        // Act
        var result = await behaviour.Handle(request, next, CancellationToken.None);

        // Assert
        Assert.That(result.IsSuccess, Is.True);
        var warningLogs = logger.Entries.Where(e => e.LogLevel == LogLevel.Warning).ToList();
        Assert.That(warningLogs, Has.Count.EqualTo(1));
        Assert.That(warningLogs[0].Message, Does.Contain("Long running request: SampleRequest (150 ms)"));
    }

    [Test]
    public async Task Handle_WhenElapsedIsUnderCustomThreshold_DoesNotLogWarning()
    {
        // Arrange: threshold = 100ms
        var logger = new TestLogger<PerformanceBehaviour<SampleRequest, Result>>();
        var options = Options.Create(new RequestLoggingOptions { SlowRequestThresholdMilliseconds = 100 });
        var timeProvider = new FakeTimeProvider();
        var behaviour = new PerformanceBehaviour<SampleRequest, Result>(logger, options, timeProvider);

        var request = new SampleRequest("TestRequest");
        RequestHandlerDelegate<Result> next = () =>
        {
            timeProvider.Advance(TimeSpan.FromMilliseconds(50));
            return Task.FromResult(Result.Success());
        };

        // Act
        var result = await behaviour.Handle(request, next, CancellationToken.None);

        // Assert
        Assert.That(result.IsSuccess, Is.True);
        var warningLogs = logger.Entries.Where(e => e.LogLevel == LogLevel.Warning).ToList();
        Assert.That(warningLogs, Is.Empty);
    }
}
