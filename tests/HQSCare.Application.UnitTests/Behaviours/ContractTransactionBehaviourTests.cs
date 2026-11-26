using HQSCare.Application.Common.Behaviours;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Models;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Behaviours;

[TestFixture]
public class ContractTransactionBehaviourTests
{
    private static readonly string[] _rollbackCalls = ["rollback", "dispose"];
    private static readonly string[] _failedCommitCalls = ["commit", "rollback", "dispose"];
    private static readonly string[] _successCalls = ["commit", "log", "dispose"];

    private sealed record ContractCommand(Guid OutputContractId) : ICommand<Result<Guid>>, IContractMutationCommand;
    private sealed record PlainContractCommand(Guid OutputContractId) : ICommand, IContractMutationCommand;
    private sealed record PlainCommand : ICommand;

    private sealed class FakeScope : IContractTransactionScope
    {
        public List<string> Calls { get; } = [];
        public bool FailCommit { get; init; }
        public bool FailAfterCommit { get; init; }
        public bool IsCommitted { get; private set; }

        public Task CommitAsync(CancellationToken ct = default)
        {
            Calls.Add("commit");
            if (FailCommit)
            {
                return Task.FromException(new InvalidOperationException("Injected commit failure."));
            }
            IsCommitted = true;
            return FailAfterCommit
                ? Task.FromException(new InvalidOperationException("Injected subscriber failure."))
                : Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken ct = default)
        {
            Calls.Add("rollback");
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            Calls.Add("dispose");
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeManager(Result<IContractTransactionScope> result) : IContractTransactionManager
    {
        public int Calls { get; private set; }

        public Task<Result<IContractTransactionScope>> BeginAsync(Guid outputContractId, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(result);
        }
    }

    private sealed class SuccessfulUnitOfWork : IUnitOfWork
    {
        public Task<Result> SaveChangesAsync(CancellationToken ct = default) => Task.FromResult(Result.Success());
    }

    [Test]
    public async Task Handle_AcquireFailure_PreservesNonGenericType()
    {
        var queue = new SecurityLogCollector();
        var manager = new FakeManager(Result.Failure<IContractTransactionScope>(CommonErrors.ConcurrencyConflict));
        var behaviour = new ContractTransactionBehaviour<PlainContractCommand, Result>(manager, new ResultFailureFactory(), queue);
        var invoked = false;
        var result = await behaviour.Handle(new PlainContractCommand(Guid.NewGuid()), () =>
        {
            invoked = true;
            return Task.FromResult(Result.Success());
        }, CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
            Assert.That(invoked, Is.False);
        });
    }

    [Test]
    public async Task Handle_AcquireFailure_PreservesGenericType()
    {
        var manager = new FakeManager(Result.Failure<IContractTransactionScope>(CommonErrors.ConcurrencyConflict));
        var behaviour = new ContractTransactionBehaviour<ContractCommand, Result<Guid>>(
            manager, new TypedResultFailureFactory<Guid>(), new SecurityLogCollector());
        var result = await behaviour.Handle(new ContractCommand(Guid.NewGuid()),
            () => throw new AssertionException("Handler must not run."), CancellationToken.None);
        Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
    }

    [Test]
    public async Task Handle_HandlerFailure_RollsBackAndDiscards()
    {
        var scope = new FakeScope();
        var queue = new SecurityLogCollector();
        var manager = new FakeManager(Result.Success<IContractTransactionScope>(scope));
        var behaviour = new ContractTransactionBehaviour<ContractCommand, Result<Guid>>(manager, new TypedResultFailureFactory<Guid>(), queue);
        var logged = false;
        var result = await behaviour.Handle(new ContractCommand(Guid.NewGuid()), () =>
        {
            queue.Enqueue(() => logged = true);
            return Task.FromResult(Result.Failure<Guid>(OutputContractErrors.ContractAlreadyCompleted));
        }, CancellationToken.None);
        queue.Execute();
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(OutputContractErrors.ContractAlreadyCompleted));
            Assert.That(scope.Calls, Is.EqualTo(_rollbackCalls));
            Assert.That(logged, Is.False);
        });
    }

    [Test]
    public void Handle_CommitBeforeFailure_DiscardsLogs()
    {
        var scope = new FakeScope { FailCommit = true };
        var queue = new SecurityLogCollector();
        var manager = new FakeManager(Result.Success<IContractTransactionScope>(scope));
        var behaviour = new ContractTransactionBehaviour<ContractCommand, Result<Guid>>(manager, new TypedResultFailureFactory<Guid>(), queue);
        var logged = false;
        Assert.ThrowsAsync<InvalidOperationException>(() => behaviour.Handle(new ContractCommand(Guid.NewGuid()), () =>
        {
            queue.Enqueue(() => logged = true);
            return Task.FromResult(Result.Success(Guid.NewGuid()));
        }, CancellationToken.None));
        queue.Execute();
        Assert.Multiple(() =>
        {
            Assert.That(scope.Calls, Is.EqualTo(_failedCommitCalls));
            Assert.That(logged, Is.False);
        });
    }

    [Test]
    public async Task Handle_Success_LogsOnlyAfterCommit()
    {
        var scope = new FakeScope();
        var queue = new SecurityLogCollector();
        var manager = new FakeManager(Result.Success<IContractTransactionScope>(scope));
        var behaviour = new ContractTransactionBehaviour<ContractCommand, Result<Guid>>(manager, new TypedResultFailureFactory<Guid>(), queue);
        var uow = new UnitOfWorkBehaviour<ContractCommand, Result<Guid>>(new SuccessfulUnitOfWork(), new TypedResultFailureFactory<Guid>(), queue);
        var id = Guid.NewGuid();
        var command = new ContractCommand(id);
        var result = await behaviour.Handle(command, () => uow.Handle(command, () =>
        {
            queue.Enqueue(() => scope.Calls.Add("log"));
            return Task.FromResult(Result.Success(id));
        }, CancellationToken.None), CancellationToken.None);
        queue.Execute();
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo(id));
            Assert.That(scope.Calls, Is.EqualTo(_successCalls));
        });
    }

    [Test]
    public void Handle_CanceledBeforeAcquire_DoesNotMutate()
    {
        var manager = new FakeManager(Result.Failure<IContractTransactionScope>(CommonErrors.ConcurrencyConflict));
        var behaviour = new ContractTransactionBehaviour<ContractCommand, Result<Guid>>(manager, new TypedResultFailureFactory<Guid>(), new SecurityLogCollector());
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.ThrowsAsync<OperationCanceledException>(() => behaviour.Handle(new ContractCommand(Guid.NewGuid()),
            () => throw new AssertionException("Handler must not run."), cancellation.Token));
        Assert.That(manager.Calls, Is.Zero);
    }

    [Test]
    public void Handle_PostCommitFailure_DoesNotAttemptRollback()
    {
        var scope = new FakeScope { FailAfterCommit = true };
        var queue = new SecurityLogCollector();
        var manager = new FakeManager(Result.Success<IContractTransactionScope>(scope));
        var behaviour = new ContractTransactionBehaviour<ContractCommand, Result<Guid>>(manager, new TypedResultFailureFactory<Guid>(), queue);
        var logged = false;
        var exception = Assert.ThrowsAsync<InvalidOperationException>(() => behaviour.Handle(new ContractCommand(Guid.NewGuid()), () =>
        {
            queue.Enqueue(() => logged = true);
            return Task.FromResult(Result.Success(Guid.NewGuid()));
        }, CancellationToken.None));
        queue.Execute();
        Assert.Multiple(() =>
        {
            Assert.That(exception!.Message, Is.EqualTo("Injected subscriber failure."));
            Assert.That(scope.IsCommitted, Is.True);
            Assert.That(scope.Calls, Has.Count.EqualTo(2));
            Assert.That(scope.Calls[0], Is.EqualTo("commit"));
            Assert.That(scope.Calls[1], Is.EqualTo("dispose"));
            Assert.That(logged, Is.False);
        });
    }

    [Test]
    public async Task Handle_NonContractCommand_DoesNotAcquireTransaction()
    {
        var manager = new FakeManager(Result.Failure<IContractTransactionScope>(CommonErrors.ConcurrencyConflict));
        var behaviour = new ContractTransactionBehaviour<PlainCommand, Result>(manager, new ResultFailureFactory(), new SecurityLogCollector());
        var result = await behaviour.Handle(new PlainCommand(), () => Task.FromResult(Result.Success()), CancellationToken.None);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(manager.Calls, Is.Zero);
        });
    }
}
