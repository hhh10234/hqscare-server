using HQSCare.Application.Common.Behaviours;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Behaviours;

[TestFixture]
public class SpatialTransactionBehaviourTests
{
    private sealed record NonSpatialCommand : IRequest<Result>;
    private sealed record SpatialTestCommand(Guid OrchardId) : IRequest<Result>, ISpatialCommand;

    private sealed record BoundaryTestCommand(Guid OrchardId) : IRequest<Result>, IOrchardBoundaryCommand;

    private sealed class FakeBoundaryLock : IOrchardBoundaryLock
    {
        public bool IsAcquired { get; set; } = true;
        public int Calls { get; private set; }

        public Task<bool> AcquireAsync(CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            Calls++;
            return Task.FromResult(IsAcquired);
        }
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Handle_BoundaryCommand_AcquiresGlobalLockBeforeHandler(bool acquired)
    {
        var manager = new FakeSpatialTransactionManager();
        var boundaryLock = new FakeBoundaryLock { IsAcquired = acquired };
        var behaviour = new SpatialTransactionBehaviour<BoundaryTestCommand, Result>(
            manager, new ResultFailureFactory(), boundaryLock);
        var called = false;
        var result = await behaviour.Handle(new BoundaryTestCommand(Guid.NewGuid()), () =>
        {
            Assert.That(boundaryLock.Calls, Is.EqualTo(1));
            Assert.That(manager.Scope.IsCommitted, Is.False);
            called = true;
            return Task.FromResult(Result.Success());
        }, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.EqualTo(acquired));
            Assert.That(called, Is.EqualTo(acquired));
            Assert.That(manager.Scope.IsCommitted, Is.EqualTo(acquired));
            Assert.That(manager.Scope.IsRolledBack, Is.EqualTo(!acquired));
            Assert.That(manager.Scope.IsDisposed, Is.True);
            if (!acquired)
            {
                Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            }
        });
    }

    [Test]
    public async Task Handle_NonBoundarySpatialCommand_DoesNotAcquireGlobalLock()
    {
        var boundaryLock = new FakeBoundaryLock { IsAcquired = false };
        var behaviour = new SpatialTransactionBehaviour<SpatialTestCommand, Result>(
            new FakeSpatialTransactionManager(), new ResultFailureFactory(), boundaryLock);

        var result = await behaviour.Handle(new SpatialTestCommand(Guid.NewGuid()),
            () => Task.FromResult(Result.Success()), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(boundaryLock.Calls, Is.Zero);
        });
    }

    private sealed class FakeSpatialScope : ISpatialTransactionScope
    {
        public bool IsAcquired { get; set; } = true;
        public bool IsCommitted { get; private set; }
        public bool IsRolledBack { get; private set; }
        public bool IsDisposed { get; private set; }

        public Task CommitAsync(CancellationToken ct = default)
        {
            IsCommitted = true;
            return Task.CompletedTask;
        }

        public Task RollbackAsync(CancellationToken ct = default)
        {
            IsRolledBack = true;
            return Task.CompletedTask;
        }

        public ValueTask DisposeAsync()
        {
            IsDisposed = true;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class FakeSpatialTransactionManager : ISpatialTransactionManager
    {
        public FakeSpatialScope Scope { get; } = new();
        public Guid LastOrchardId { get; private set; }

        public Task<ISpatialTransactionScope> BeginSpatialTransactionAsync(Guid orchardId, CancellationToken ct = default)
        {
            LastOrchardId = orchardId;
            return Task.FromResult<ISpatialTransactionScope>(Scope);
        }
    }

    [Test]
    public async Task Handle_WhenRequestIsNotSpatialCommand_ShouldBypassTransaction()
    {
        var manager = new FakeSpatialTransactionManager();
        var failureFactory = new ResultFailureFactory();
        var behaviour = new SpatialTransactionBehaviour<NonSpatialCommand, Result>(manager, failureFactory, new FakeBoundaryLock());

        var nextCalled = false;
        RequestHandlerDelegate<Result> next = () =>
        {
            nextCalled = true;
            return Task.FromResult(Result.Success());
        };

        var result = await behaviour.Handle(new NonSpatialCommand(), next, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(nextCalled, Is.True);
            Assert.That(manager.LastOrchardId, Is.EqualTo(Guid.Empty));
            Assert.That(manager.Scope.IsDisposed, Is.False);
        });
    }

    [Test]
    public async Task Handle_WhenLockCannotBeAcquired_ShouldReturnConcurrencyConflict()
    {
        var manager = new FakeSpatialTransactionManager();
        manager.Scope.IsAcquired = false;

        var failureFactory = new ResultFailureFactory();
        var behaviour = new SpatialTransactionBehaviour<SpatialTestCommand, Result>(manager, failureFactory, new FakeBoundaryLock());

        var nextCalled = false;
        RequestHandlerDelegate<Result> next = () =>
        {
            nextCalled = true;
            return Task.FromResult(Result.Success());
        };

        var orchardId = Guid.NewGuid();
        var result = await behaviour.Handle(new SpatialTestCommand(orchardId), next, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(nextCalled, Is.False);
            Assert.That(manager.LastOrchardId, Is.EqualTo(orchardId));
            Assert.That(manager.Scope.IsDisposed, Is.True);
        });
    }

    [Test]
    public async Task Handle_WhenSuccessful_ShouldCommitScope()
    {
        var manager = new FakeSpatialTransactionManager();
        var failureFactory = new ResultFailureFactory();
        var behaviour = new SpatialTransactionBehaviour<SpatialTestCommand, Result>(manager, failureFactory, new FakeBoundaryLock());

        RequestHandlerDelegate<Result> next = () => Task.FromResult(Result.Success());

        var orchardId = Guid.NewGuid();
        var result = await behaviour.Handle(new SpatialTestCommand(orchardId), next, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(manager.Scope.IsCommitted, Is.True);
            Assert.That(manager.Scope.IsRolledBack, Is.False);
            Assert.That(manager.Scope.IsDisposed, Is.True);
        });
    }

    [Test]
    public async Task Handle_WhenHandlerFails_ShouldRollbackScope()
    {
        var manager = new FakeSpatialTransactionManager();
        var failureFactory = new ResultFailureFactory();
        var behaviour = new SpatialTransactionBehaviour<SpatialTestCommand, Result>(manager, failureFactory, new FakeBoundaryLock());

        var error = Error.NotFound("Test", "Not found");
        RequestHandlerDelegate<Result> next = () => Task.FromResult(Result.Failure(error));

        var orchardId = Guid.NewGuid();
        var result = await behaviour.Handle(new SpatialTestCommand(orchardId), next, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(manager.Scope.IsCommitted, Is.False);
            Assert.That(manager.Scope.IsRolledBack, Is.True);
            Assert.That(manager.Scope.IsDisposed, Is.True);
        });
    }

    [Test]
    public void Handle_WhenHandlerThrows_ShouldRollbackScopeAndRethrow()
    {
        var manager = new FakeSpatialTransactionManager();
        var failureFactory = new ResultFailureFactory();
        var behaviour = new SpatialTransactionBehaviour<SpatialTestCommand, Result>(manager, failureFactory, new FakeBoundaryLock());

        RequestHandlerDelegate<Result> next = () => throw new InvalidOperationException("DB error");

        var orchardId = Guid.NewGuid();
        Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await behaviour.Handle(new SpatialTestCommand(orchardId), next, CancellationToken.None));

        Assert.Multiple(() =>
        {
            Assert.That(manager.Scope.IsCommitted, Is.False);
            Assert.That(manager.Scope.IsRolledBack, Is.True);
            Assert.That(manager.Scope.IsDisposed, Is.True);
        });
    }
}
