using Microsoft.Extensions.Logging;

namespace HQSCare.Api.IntegrationTests.Common;

public sealed class SupplyRequestFailureLogger : ILoggerProvider
{
    public Exception? LastException { get; private set; }
    public ILogger CreateLogger(string categoryName) => new Capture(this);
    public void Dispose() { }

    private sealed class Capture(SupplyRequestFailureLogger owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Error;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (exception is not null)
            {
                owner.LastException = exception;
            }
        }
    }
}
