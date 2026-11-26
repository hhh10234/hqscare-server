using System.Collections.Concurrent;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence.Services;
using Microsoft.Extensions.Logging;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Services;

/// <summary>
/// Unit tests for <see cref="WorkerPortalLockCoordinator"/> covering sp_getapplock return-code mapping
/// (-1/-2/-3/-99, 0/1), clean rollback, no-retry guarantees, relative lock ordering, and PII-safe logging.
/// Mapped to Report-5.1_Unit-Test case UT-WPT-049 and SPEC §5.3.
/// </summary>
[TestFixture]
public sealed class WorkerPortalLockCoordinatorTests
{
    private FakeWorkerPortalTransactionFactory _transactionFactory = null!;
    private FakeLogger<WorkerPortalLockCoordinator> _logger = null!;
    private WorkerPortalLockCoordinator _coordinator = null!;

    [SetUp]
    public void SetUp()
    {
        _transactionFactory = new FakeWorkerPortalTransactionFactory();
        _logger = new FakeLogger<WorkerPortalLockCoordinator>();
        _coordinator = new WorkerPortalLockCoordinator(_transactionFactory, _logger);
    }

    [Test]
    public async Task UT_WPT_049_AcquireLocks_WhenAppLockReturnsMinus1Timeout_RollsBackWithoutRetryAndReturnsCoordinationUnavailable()
    {
        var taskId = Guid.NewGuid();
        _transactionFactory.Session.NextReturnCodes.Enqueue(-1);

        var result = await _coordinator.ExecuteAsync(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, taskId)],
            _ => Task.FromResult(Result.Success("unreachable")),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(WorkerPortalErrors.CoordinationUnavailable.Code));
            Assert.That(_transactionFactory.Session.AcquireCallCount, Is.EqualTo(1), "Must not auto-retry on sp_getapplock -1 timeout.");
            Assert.That(_transactionFactory.Session.LastTimeoutMilliseconds, Is.EqualTo(5000));
            Assert.That(_transactionFactory.Session.RollbackCount, Is.EqualTo(1));
            Assert.That(_transactionFactory.Session.CommitCount, Is.EqualTo(0));
            Assert.That(_transactionFactory.Session.DisposedCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task UT_WPT_049_AcquireLocks_WhenAppLockReturnsMinus2WithOpenTransport_RollsBackWithoutRetryAndReturnsCoordinationUnavailable()
    {
        var taskId = Guid.NewGuid();
        _transactionFactory.Session.IsTransportConnected = true;
        _transactionFactory.Session.NextReturnCodes.Enqueue(-2);

        var result = await _coordinator.ExecuteAsync(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, taskId)],
            _ => Task.FromResult(Result.Success("unreachable")),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(WorkerPortalErrors.CoordinationUnavailable.Code));
            Assert.That(_transactionFactory.Session.AcquireCallCount, Is.EqualTo(1), "Must not auto-retry on sp_getapplock -2 cancel.");
            Assert.That(_transactionFactory.Session.RollbackCount, Is.EqualTo(1));
            Assert.That(_transactionFactory.Session.CommitCount, Is.EqualTo(0));
            Assert.That(_transactionFactory.Session.DisposedCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task UT_WPT_049_AcquireLocks_WhenAppLockReturnsMinus2WithDisconnectedTransport_RollsBackCleanlyWithoutRetry()
    {
        var taskId = Guid.NewGuid();
        _transactionFactory.Session.IsTransportConnected = false;
        _transactionFactory.Session.NextReturnCodes.Enqueue(-2);

        var result = await _coordinator.ExecuteAsync(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, taskId)],
            _ => Task.FromResult(Result.Success("unreachable")),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.Not.EqualTo("Common.ClientClosedRequest"));
            Assert.That(_transactionFactory.Session.AcquireCallCount, Is.EqualTo(1), "Must not auto-retry when transport disconnected.");
            Assert.That(_transactionFactory.Session.RollbackCount, Is.EqualTo(1));
            Assert.That(_transactionFactory.Session.CommitCount, Is.EqualTo(0));
            Assert.That(_transactionFactory.Session.DisposedCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task UT_WPT_049_AcquireLocks_WhenAppLockReturnsMinus3DeadlockVictim_RollsBackWithoutRetryAndReturnsConcurrencyConflict()
    {
        var taskId = Guid.NewGuid();
        _transactionFactory.Session.NextReturnCodes.Enqueue(-3);

        var result = await _coordinator.ExecuteAsync(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, taskId)],
            _ => Task.FromResult(Result.Success("unreachable")),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Conflict));
            Assert.That(_transactionFactory.Session.AcquireCallCount, Is.EqualTo(1), "Must not auto-retry on sp_getapplock -3 deadlock victim.");
            Assert.That(_transactionFactory.Session.RollbackCount, Is.EqualTo(1));
            Assert.That(_transactionFactory.Session.CommitCount, Is.EqualTo(0));
            Assert.That(_transactionFactory.Session.DisposedCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task UT_WPT_049_AcquireLocks_WhenAppLockReturnsMinus99UnexpectedNegative_RollsBackReturnsUnexpectedErrorAndLogsSafely()
    {
        var taskId = Guid.NewGuid();
        _transactionFactory.Session.NextReturnCodes.Enqueue(-99);

        var result = await _coordinator.ExecuteAsync(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, taskId)],
            _ => Task.FromResult(Result.Success("unreachable")),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo("Common.UnexpectedError"));
            Assert.That(result.Error.Type, Is.EqualTo(ErrorType.Failure));
            Assert.That(_transactionFactory.Session.AcquireCallCount, Is.EqualTo(1), "Must not auto-retry on unexpected negative return code.");
            Assert.That(_transactionFactory.Session.RollbackCount, Is.EqualTo(1));
            Assert.That(_transactionFactory.Session.CommitCount, Is.EqualTo(0));
            Assert.That(_transactionFactory.Session.DisposedCount, Is.EqualTo(1));
            Assert.That(_logger.Entries, Is.Not.Empty, "Unexpected lock return code must emit structured infrastructure diagnostic.");
            Assert.That(_logger.Entries.Any(e => e.Level >= LogLevel.Warning), Is.True);
            Assert.That(_logger.Entries.All(e =>
                !e.Message.Contains("sp_getapplock", StringComparison.OrdinalIgnoreCase) &&
                !e.Message.Contains("Server=", StringComparison.OrdinalIgnoreCase) &&
                !e.Message.Contains("Bearer ", StringComparison.OrdinalIgnoreCase)),
                Is.True,
                "Diagnostic log must omit raw SQL statements, connection strings, and credentials.");
        });
    }

    [TestCase(0)]
    [TestCase(1)]
    public async Task UT_WPT_049_AcquireLocks_WhenAppLockReturnsZeroOrOne_SucceedsAndCommitsWithoutRollback(int returnCode)
    {
        var taskId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        _transactionFactory.Session.NextReturnCodes.Enqueue(returnCode);
        _transactionFactory.Session.NextReturnCodes.Enqueue(returnCode);

        var result = await _coordinator.ExecuteAsync(
            [
                new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, taskId),
                new WorkerPortalLockRequest(WorkerPortalLockResourceKind.WorkerRegistry, orchardId)
            ],
            _ => Task.FromResult(Result.Success("ok")),
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.EqualTo("ok"));
            Assert.That(_transactionFactory.Session.AcquireCallCount, Is.EqualTo(2));
            Assert.That(_transactionFactory.Session.AcquiredResources, Has.Count.EqualTo(2));
            Assert.That(_transactionFactory.Session.AcquiredResources[0], Does.Contain("CareTask_Security_"));
            Assert.That(_transactionFactory.Session.AcquiredResources[1], Does.Contain("WorkerRegistry_"));
            Assert.That(_transactionFactory.Session.CommitCount, Is.EqualTo(1));
            Assert.That(_transactionFactory.Session.RollbackCount, Is.EqualTo(0));
            Assert.That(_transactionFactory.Session.DisposedCount, Is.EqualTo(1));
        });
    }

    [Test]
    public void AcquireLocks_WhenLocksAreOutOfRelativeOrder_FailsClosedBeforeAcquiringOutOfOrderLock()
    {
        var taskId = Guid.NewGuid();
        var orchardId = Guid.NewGuid();

        Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await _coordinator.ExecuteAsync(
                [
                    new WorkerPortalLockRequest(WorkerPortalLockResourceKind.WorkerRegistry, orchardId),
                    new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, taskId)
                ],
                _ => Task.FromResult(Result.Success("unreachable")),
                CancellationToken.None);
        });

        Assert.Multiple(() =>
        {
            Assert.That(_transactionFactory.Session.AcquireCallCount, Is.EqualTo(0),
                "Out-of-order lock request must fail before calling sp_getapplock.");
            Assert.That(_transactionFactory.Session.CommitCount, Is.EqualTo(0));
        });
    }

    private sealed class FakeWorkerPortalTransactionFactory : IWorkerPortalTransactionFactory
    {
        public FakeWorkerPortalTransactionSession Session { get; } = new();

        public Task<IWorkerPortalTransactionSession> BeginTransactionAsync(CancellationToken ct = default)
            => Task.FromResult<IWorkerPortalTransactionSession>(Session);
    }

    private sealed class FakeWorkerPortalTransactionSession : IWorkerPortalTransactionSession
    {
        public Queue<int> NextReturnCodes { get; } = new();
        public List<string> AcquiredResources { get; } = [];
        public int AcquireCallCount { get; private set; }
        public int LastTimeoutMilliseconds { get; private set; }
        public int CommitCount { get; private set; }
        public int RollbackCount { get; private set; }
        public int DisposedCount { get; private set; }
        public bool IsTransportConnected { get; set; } = true;

        public Task<int> AcquireAppLockAsync(string resourceName, int timeoutMilliseconds, CancellationToken ct = default)
        {
            AcquireCallCount++;
            LastTimeoutMilliseconds = timeoutMilliseconds;
            AcquiredResources.Add(resourceName);
            var code = NextReturnCodes.Count > 0 ? NextReturnCodes.Dequeue() : 0;
            return Task.FromResult(code);
        }

        public Task CommitAsync(CancellationToken ct = default)
        {
            CommitCount++;
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken ct = default)
        {
            RollbackCount++;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            DisposedCount++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeLogger<T> : ILogger<T>
    {
        public ConcurrentQueue<LogEntry> Entries { get; } = new();

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Enqueue(new LogEntry(logLevel, eventId, formatter(state, exception), exception));
        }

        public sealed record LogEntry(LogLevel Level, EventId EventId, string Message, Exception? Exception);

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();
            public void Dispose() { }
        }
    }
}
