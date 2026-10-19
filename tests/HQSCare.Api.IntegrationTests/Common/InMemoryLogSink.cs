using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;

namespace HQSCare.Api.IntegrationTests.Common;

internal sealed class InMemoryLogSink : ILogEventSink
{
    private readonly ConcurrentBag<LogEvent> _events = [];

    public IReadOnlyCollection<LogEvent> Events => _events;

    public void Emit(LogEvent logEvent)
    {
        _events.Add(logEvent);
    }
}
