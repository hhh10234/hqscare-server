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
public class UnitOfWorkBehaviourSecurityLogTests
{
    private sealed record TestCommand : ICommand;

    private sealed class FakeUnitOfWork(Result saveResult) : IUnitOfWork
    {
        public int SaveChangesCalls { get; private set; }

        public Task<Result> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveChangesCalls++;
            return Task.FromResult(saveResult);
        }
    }

    private sealed class ConfigurableUnitOfWork : IUnitOfWork
    {
        public int SaveChangesCalls { get; private set; }
        public List<CancellationToken> ObservedTokens { get; } = [];
        public Func<CancellationToken, Task<Result>> SaveHandler { get; set; } = _ => Task.FromResult(Result.Success());

        public ConfigurableUnitOfWork() { }

        public ConfigurableUnitOfWork(Result defaultResult)
        {
            SaveHandler = _ => Task.FromResult(defaultResult);
        }

        public Task<Result> SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            SaveChangesCalls++;
            ObservedTokens.Add(cancellationToken);
            return SaveHandler(cancellationToken);
        }
    }

    [Test]
    public async Task Handle_WhenSaveSucceeds_ExecutesQueuedSecurityLogAction()
    {
        // Arrange
        var uow = new FakeUnitOfWork(Result.Success());
        var queue = new SecurityLogCollector();
        var failureFactory = new ResultFailureFactory();
        var behaviour = new UnitOfWorkBehaviour<TestCommand, Result>(uow, failureFactory, queue);

        var executed = false;

        // Act
        var result = await behaviour.Handle(
            new TestCommand(),
            () =>
            {
                queue.Enqueue(() => executed = true);
                return Task.FromResult(Result.Success());
            },
            CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(uow.SaveChangesCalls, Is.EqualTo(1));
            Assert.That(executed, Is.True, "Queued security log action must execute after successful SaveChanges.");
        });
    }

    [Test]
    public async Task Handle_WhenSaveFails_DoesNotExecuteQueuedSecurityLogAction()
    {
        // Arrange
        var concurrencyError = CommonErrors.ConcurrencyConflict;
        var uow = new FakeUnitOfWork(Result.Failure(concurrencyError));
        var queue = new SecurityLogCollector();
        var failureFactory = new ResultFailureFactory();
        var behaviour = new UnitOfWorkBehaviour<TestCommand, Result>(uow, failureFactory, queue);

        var executed = false;

        // Act
        var result = await behaviour.Handle(
            new TestCommand(),
            () =>
            {
                queue.Enqueue(() => executed = true);
                return Task.FromResult(Result.Success());
            },
            CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(concurrencyError));
            Assert.That(uow.SaveChangesCalls, Is.EqualTo(1));
            Assert.That(executed, Is.False, "Queued security log action must NOT execute when SaveChanges fails.");
        });
    }

    [Test]
    public async Task Handle_WhenHandlerResponseFails_DoesNotCallSaveChangesAndDoesNotExecuteQueuedLogAction()
    {
        // Arrange
        var uow = new FakeUnitOfWork(Result.Success());
        var queue = new SecurityLogCollector();
        var failureFactory = new ResultFailureFactory();
        var behaviour = new UnitOfWorkBehaviour<TestCommand, Result>(uow, failureFactory, queue);

        var executed = false;
        var businessError = Error.Validation("Some.Error", "Validation failed");

        // Act
        var result = await behaviour.Handle(
            new TestCommand(),
            () =>
            {
                queue.Enqueue(() => executed = true);
                return Task.FromResult(Result.Failure(businessError));
            },
            CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(businessError));
            Assert.That(uow.SaveChangesCalls, Is.EqualTo(0));
            Assert.That(executed, Is.False, "Queued security log action must NOT execute when handler returns failure.");
        });
    }

    [Test]
    public async Task Handle_WhenCancellationTokenAlreadyCanceled_ThrowsOperationCanceledExceptionAndDoesNotInvokeHandlerOrSave()
    {
        // Arrange (REG-02)
        var uow = new ConfigurableUnitOfWork(Result.Success());
        var queue = new SecurityLogCollector();
        var failureFactory = new ResultFailureFactory();
        var behaviour = new UnitOfWorkBehaviour<TestCommand, Result>(uow, failureFactory, queue);

        using var cts = new CancellationTokenSource();
        await cts.CancelAsync(); // Token is pre-canceled

        var handlerInvoked = false;

        // Act & Assert
        var ex = Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await behaviour.Handle(
                new TestCommand(),
                () =>
                {
                    handlerInvoked = true;
                    return Task.FromResult(Result.Success());
                },
                cts.Token);
        });

        Assert.Multiple(() =>
        {
            Assert.That(ex!.CancellationToken, Is.EqualTo(cts.Token));
            Assert.That(handlerInvoked, Is.False, "Handler must NOT be invoked when pre-canceled.");
            Assert.That(uow.SaveChangesCalls, Is.EqualTo(0), "SaveChanges must NOT be called when pre-canceled.");
        });
    }

    [Test]
    public async Task Handle_WhileSaveIsPending_SecurityLogActionIsNotExecutedUntilSaveCompletesSuccessfully()
    {
        // Arrange (REG-03)
        var saveStarted = new SemaphoreSlim(0, 1);
        var allowSaveComplete = new SemaphoreSlim(0, 1);
        using var testCts = new CancellationTokenSource();
        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        var uow = new ConfigurableUnitOfWork();
        uow.SaveHandler = async ct =>
        {
            saveStarted.Release();
            await allowSaveComplete.WaitAsync(ct);
            return Result.Success();
        };

        var queue = new SecurityLogCollector();
        var failureFactory = new ResultFailureFactory();
        var behaviour = new UnitOfWorkBehaviour<TestCommand, Result>(uow, failureFactory, queue);

        var actionExecuted = false;

        Task<Result>? handleTask = null;
        Task? saveStartedTask = null;
        try
        {
            // Act: Bắt đầu Handle
            handleTask = behaviour.Handle(
                new TestCommand(),
                () =>
                {
                    queue.Enqueue(() => actionExecuted = true);
                    return Task.FromResult(Result.Success());
                },
                testCts.Token);

            // Chờ SaveChanges được gọi và đi vào trạng thái chờ, phát hiện nếu Handle kết thúc sớm hoặc timeout
            saveStartedTask = saveStarted.WaitAsync(timeoutCts.Token);
            await Task.WhenAny(saveStartedTask, handleTask);

            Assert.That(saveStartedTask.IsCompletedSuccessfully, Is.True,
                handleTask.IsCompleted
                    ? "Handle completed prematurely before SaveChangesAsync was entered."
                    : "Timed out waiting for SaveChangesAsync to be entered.");

            // Xác nhận Save đã được gọi và đang pending trước khi cho phép hoàn tất Save
            Assert.Multiple(() =>
            {
                Assert.That(uow.SaveChangesCalls, Is.EqualTo(1), "SaveChanges must be called.");
                Assert.That(handleTask.IsCompleted, Is.False, "Handle must still be pending because SaveChanges is not completed.");
                Assert.That(actionExecuted, Is.False, "Security log action must NOT execute while SaveChanges is still pending.");
            });

            // Cho phép Save hoàn tất success
            allowSaveComplete.Release();

            // Chờ Handle hoàn tất có giới hạn thời gian (chống treo nếu Handle không kết thúc)
            using var handleTimeoutCts = new CancellationTokenSource();
            var handleTimeoutTask = Task.Delay(TimeSpan.FromSeconds(5), handleTimeoutCts.Token);
            var handleCompleteTask = await Task.WhenAny(handleTask, handleTimeoutTask);

            Assert.That(handleCompleteTask, Is.SameAs(handleTask), "Handle did not complete within allotted timeout after Save completed.");
            await handleTimeoutCts.CancelAsync();

            var result = await handleTask;

            Assert.Multiple(() =>
            {
                Assert.That(result.IsSuccess, Is.True);
                Assert.That(actionExecuted, Is.True, "Security log action must execute after SaveChanges completes successfully.");
            });
        }
        finally
        {
            await testCts.CancelAsync();
            await timeoutCts.CancelAsync();

            if (saveStartedTask != null)
            {
                try
                {
                    await saveStartedTask;
                }
                catch (OperationCanceledException ex) when (timeoutCts.IsCancellationRequested)
                {
                    await TestContext.Out.WriteLineAsync($"Observed waiter cancellation in cleanup: {ex.Message}");
                }
            }

            // Đảm bảo không treo continuation nếu assertion thất bại
            if (allowSaveComplete.CurrentCount == 0)
            {
                allowSaveComplete.Release();
            }

            if (handleTask != null)
            {
                // The timer is cancelled once WhenAny returns so a finished handler does not leave a pending delay behind (CA2027).
                using var cleanupTimeout = new CancellationTokenSource();
                var cleanupCompleteTask = await Task.WhenAny(handleTask, Task.Delay(TimeSpan.FromSeconds(2), cleanupTimeout.Token));
                await cleanupTimeout.CancelAsync();
                if (cleanupCompleteTask == handleTask)
                {
                    try
                    {
                        await handleTask;
                    }
                    catch (Exception ex)
                    {
                        await TestContext.Out.WriteLineAsync($"Observed background task exception in cleanup: {ex.Message}");
                    }
                try
                {
                    await handleTask.WaitAsync(TimeSpan.FromSeconds(2));
                }
                catch (Exception ex)
                {
                    await TestContext.Out.WriteLineAsync($"Observed background task exception in cleanup: {ex.Message}");
                }
            }

            if (handleTask == null || handleTask.IsCompleted)
            {
                saveStarted.Dispose();
                allowSaveComplete.Dispose();
            }
        }
    }

    [Test]
    public async Task Handle_WhenHandlerFailsThenSubsequentCommandSucceeds_DoesNotEmitStaleSecurityLog()
    {
        // Arrange (RED-01)
        var uow = new ConfigurableUnitOfWork(Result.Success());
        var queue = new SecurityLogCollector();
        var failureFactory = new ResultFailureFactory();
        var behaviour = new UnitOfWorkBehaviour<TestCommand, Result>(uow, failureFactory, queue);

        var log1Calls = 0;
        var log2Calls = 0;
        var businessError = Error.Validation("Some.BusinessError", "Operation rejected");

        // Act 1: Command 1 enqueue rồi handler trả failure
        var result1 = await behaviour.Handle(
            new TestCommand(),
            () =>
            {
                queue.Enqueue(() => log1Calls++);
                return Task.FromResult(Result.Failure(businessError));
            },
            CancellationToken.None);

        // Act 2: Command 2 enqueue rồi handler trả success
        var result2 = await behaviour.Handle(
            new TestCommand(),
            () =>
            {
                queue.Enqueue(() => log2Calls++);
                return Task.FromResult(Result.Success());
            },
            CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result1.IsFailure, Is.True);
            Assert.That(result1.Error, Is.EqualTo(businessError));
            Assert.That(result2.IsSuccess, Is.True);
            Assert.That(uow.SaveChangesCalls, Is.EqualTo(1));
            Assert.That(log1Calls, Is.EqualTo(0), "Stale security log from failed handler must NOT be emitted.");
            Assert.That(log2Calls, Is.EqualTo(1), "Security log from successful command must be emitted exactly once.");
        });
    }

    [Test]
    public async Task Handle_WhenSaveFailsThenSubsequentCommandSucceeds_DoesNotEmitStaleSecurityLog()
    {
        // Arrange (RED-02)
        var concurrencyError = CommonErrors.ConcurrencyConflict;
        var uow = new ConfigurableUnitOfWork();
        var queue = new SecurityLogCollector();
        var failureFactory = new ResultFailureFactory();
        var behaviour = new UnitOfWorkBehaviour<TestCommand, Result>(uow, failureFactory, queue);

        var log1Calls = 0;
        var log2Calls = 0;

        // Act 1: Command 1 handler success nhưng save failure
        uow.SaveHandler = _ => Task.FromResult(Result.Failure(concurrencyError));
        var result1 = await behaviour.Handle(
            new TestCommand(),
            () =>
            {
                queue.Enqueue(() => log1Calls++);
                return Task.FromResult(Result.Success());
            },
            CancellationToken.None);

        // Act 2: Command 2 handler success và save success
        uow.SaveHandler = _ => Task.FromResult(Result.Success());
        var result2 = await behaviour.Handle(
            new TestCommand(),
            () =>
            {
                queue.Enqueue(() => log2Calls++);
                return Task.FromResult(Result.Success());
            },
            CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result1.IsFailure, Is.True);
            Assert.That(result1.Error, Is.EqualTo(concurrencyError));
            Assert.That(result2.IsSuccess, Is.True);
            Assert.That(uow.SaveChangesCalls, Is.EqualTo(2));
            Assert.That(log1Calls, Is.EqualTo(0), "Stale security log from failed SaveChanges must NOT be emitted.");
            Assert.That(log2Calls, Is.EqualTo(1), "Security log from successful command must be emitted exactly once.");
        });
    }

    [Test]
    public async Task Handle_WhenHandlerThrowsThenSubsequentCommandSucceeds_DoesNotEmitStaleSecurityLog()
    {
        // Arrange (RED-03)
        var uow = new ConfigurableUnitOfWork(Result.Success());
        var queue = new SecurityLogCollector();
        var failureFactory = new ResultFailureFactory();
        var behaviour = new UnitOfWorkBehaviour<TestCommand, Result>(uow, failureFactory, queue);

        var log1Calls = 0;
        var log2Calls = 0;

        // Act 1: Command 1 handler enqueue rồi ném Exception
        var ex = Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await behaviour.Handle(
                new TestCommand(),
                () =>
                {
                    queue.Enqueue(() => log1Calls++);
                    throw new InvalidOperationException("Handler exploded");
                },
                CancellationToken.None);
        });
        Assert.That(ex!.Message, Is.EqualTo("Handler exploded"));

        // Act 2: Command 2 handler success
        var result2 = await behaviour.Handle(
            new TestCommand(),
            () =>
            {
                queue.Enqueue(() => log2Calls++);
                return Task.FromResult(Result.Success());
            },
            CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result2.IsSuccess, Is.True);
            Assert.That(uow.SaveChangesCalls, Is.EqualTo(1));
            Assert.That(log1Calls, Is.EqualTo(0), "Stale security log from handler throwing exception must NOT be emitted.");
            Assert.That(log2Calls, Is.EqualTo(1), "Security log from successful command must be emitted exactly once.");
        });
    }

    [Test]
    public async Task Handle_WhenSaveThrowsThenSubsequentCommandSucceeds_DoesNotEmitStaleSecurityLog()
    {
        // Arrange (RED-04)
        var uow = new ConfigurableUnitOfWork();
        var queue = new SecurityLogCollector();
        var failureFactory = new ResultFailureFactory();
        var behaviour = new UnitOfWorkBehaviour<TestCommand, Result>(uow, failureFactory, queue);

        var log1Calls = 0;
        var log2Calls = 0;

        // Act 1: Command 1 SaveChanges ném Exception
        uow.SaveHandler = _ => throw new InvalidOperationException("Save exploded");
        var ex = Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            await behaviour.Handle(
                new TestCommand(),
                () =>
                {
                    queue.Enqueue(() => log1Calls++);
                    return Task.FromResult(Result.Success());
                },
                CancellationToken.None);
        });
        Assert.That(ex!.Message, Is.EqualTo("Save exploded"));

        // Act 2: Command 2 SaveChanges success
        uow.SaveHandler = _ => Task.FromResult(Result.Success());
        var result2 = await behaviour.Handle(
            new TestCommand(),
            () =>
            {
                queue.Enqueue(() => log2Calls++);
                return Task.FromResult(Result.Success());
            },
            CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result2.IsSuccess, Is.True);
            Assert.That(uow.SaveChangesCalls, Is.EqualTo(2));
            Assert.That(log1Calls, Is.EqualTo(0), "Stale security log from SaveChanges throwing exception must NOT be emitted.");
            Assert.That(log2Calls, Is.EqualTo(1), "Security log from successful command must be emitted exactly once.");
        });
    }

    [Test]
    public async Task Handle_WhenHandlerCanceledThenSubsequentCommandSucceeds_DoesNotEmitStaleSecurityLog()
    {
        // Arrange (RED-05)
        var uow = new ConfigurableUnitOfWork(Result.Success());
        var queue = new SecurityLogCollector();
        var failureFactory = new ResultFailureFactory();
        var behaviour = new UnitOfWorkBehaviour<TestCommand, Result>(uow, failureFactory, queue);

        var log1Calls = 0;
        var log2Calls = 0;
        using var cts1 = new CancellationTokenSource();

        // Act 1: Command 1 handler enqueue rồi cancel token thật và ném OperationCanceledException
        var ex1 = Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await behaviour.Handle(
                new TestCommand(),
                async () =>
                {
                    queue.Enqueue(() => log1Calls++);
                    await cts1.CancelAsync();
                    throw new OperationCanceledException(cts1.Token);
                },
                cts1.Token);
        });

        // Act 2: Command 2 token chưa hủy (CancellationToken.None), thành công
        var result2 = await behaviour.Handle(
            new TestCommand(),
            () =>
            {
                queue.Enqueue(() => log2Calls++);
                return Task.FromResult(Result.Success());
            },
            CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(ex1!.CancellationToken, Is.EqualTo(cts1.Token));
            Assert.That(result2.IsSuccess, Is.True);
            Assert.That(uow.SaveChangesCalls, Is.EqualTo(1));
            Assert.That(log1Calls, Is.EqualTo(0), "Stale security log from canceled handler must NOT be emitted.");
            Assert.That(log2Calls, Is.EqualTo(1), "Security log from successful command must be emitted exactly once.");
        });
    }

    [Test]
    public async Task Handle_WhenSaveCanceledThenSubsequentCommandSucceeds_DoesNotEmitStaleSecurityLog()
    {
        // Arrange (RED-06)
        var uow = new ConfigurableUnitOfWork();
        var queue = new SecurityLogCollector();
        var failureFactory = new ResultFailureFactory();
        var behaviour = new UnitOfWorkBehaviour<TestCommand, Result>(uow, failureFactory, queue);

        var log1Calls = 0;
        var log2Calls = 0;
        using var cts1 = new CancellationTokenSource();

        // Act 1: Command 1 SaveChanges nhận token, cancel thật và ném OperationCanceledException
        uow.SaveHandler = async ct =>
        {
            await cts1.CancelAsync();
            throw new OperationCanceledException(ct);
        };

        var ex1 = Assert.ThrowsAsync<OperationCanceledException>(async () =>
        {
            await behaviour.Handle(
                new TestCommand(),
                () =>
                {
                    queue.Enqueue(() => log1Calls++);
                    return Task.FromResult(Result.Success());
                },
                cts1.Token);
        });

        // Act 2: Command 2 SaveChanges success với CancellationToken.None
        uow.SaveHandler = _ => Task.FromResult(Result.Success());
        var result2 = await behaviour.Handle(
            new TestCommand(),
            () =>
            {
                queue.Enqueue(() => log2Calls++);
                return Task.FromResult(Result.Success());
            },
            CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(ex1!.CancellationToken, Is.EqualTo(cts1.Token));
            Assert.That(result2.IsSuccess, Is.True);
            Assert.That(uow.SaveChangesCalls, Is.EqualTo(2));
            Assert.That(uow.ObservedTokens[0], Is.EqualTo(cts1.Token));
            Assert.That(uow.ObservedTokens[1], Is.EqualTo(CancellationToken.None));
            Assert.That(log1Calls, Is.EqualTo(0), "Stale security log from canceled SaveChanges must NOT be emitted.");
            Assert.That(log2Calls, Is.EqualTo(1), "Security log from successful command must be emitted exactly once.");
        });
    }

    [Test]
    public void Execute_WhenActionThrows_FailsFastDropsRemainingTailAndDoesNotReplayOnSubsequentCalls()
    {
        // Arrange (RED-07)
        var collector = new SecurityLogCollector();
        var aCalls = 0;
        var bCalls = 0;
        var cCalls = 0;
        var dCalls = 0;

        collector.Enqueue(() => aCalls++);
        collector.Enqueue(() =>
        {
            bCalls++;
            throw new InvalidOperationException("Action B failed");
        });
        collector.Enqueue(() => cCalls++);

        // Act 1: Lần Execute đầu
        var ex = Assert.Throws<InvalidOperationException>(() => collector.Execute());
        Assert.That(ex!.Message, Is.EqualTo("Action B failed"));
        Assert.Multiple(() =>
        {
            Assert.That(aCalls, Is.EqualTo(1));
            Assert.That(bCalls, Is.EqualTo(1));
            Assert.That(cCalls, Is.EqualTo(0), "Action C must be dropped after Action B throws.");
        });

        // Act 2: Lần Execute thứ hai - không throw và không replay A, B, C
        Assert.DoesNotThrow(() => collector.Execute());
        Assert.Multiple(() =>
        {
            Assert.That(aCalls, Is.EqualTo(1), "Action A must not replay.");
            Assert.That(bCalls, Is.EqualTo(1), "Action B must not replay.");
            Assert.That(cCalls, Is.EqualTo(0), "Action C was dropped and must not execute.");
        });

        // Act 3: Enqueue D mới rồi Execute - chỉ D chạy
        collector.Enqueue(() => dCalls++);
        collector.Execute();
        Assert.Multiple(() =>
        {
            Assert.That(aCalls, Is.EqualTo(1));
            Assert.That(bCalls, Is.EqualTo(1));
            Assert.That(cCalls, Is.EqualTo(0));
            Assert.That(dCalls, Is.EqualTo(1), "New Action D must execute in subsequent batch.");
        });
    }
}
