using HQSCare.Domain.Common;
using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Services;
using HQSCare.Infrastructure.UnitTests.Harness;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Services;

/// <summary>
/// Supervisor seam unit tests for <see cref="DecoderWorkerPool"/> verifying concurrency ceiling (5 slots),
/// bounded queue saturation rejection (15 total limit), end-to-end 2.0s startup watchdog,
/// single-request terminate-wait-reap protocol, and exit-unconfirmed quarantine safety (ERR-32, NFR-01, NFR-02).
/// Mapped to Report-5.1_Unit-Test cases UT-DEC-001..005.
/// Interface alignment: Production IJobObjectService and WindowsJobObjectService implement the approved bool CloseHandle contract.
/// Review 21 alignment: Verified shutdown exit proof before wrapper disposal, claim-before-use handshake before action start,
/// external cleanup outside _stateLock, and rooted static tracker consumer without catch-drop liability.
/// UNVERIFIED: Native P/Invoke kernel behavior under extreme OS memory exhaustion.
/// AvailablePermitCount after Dispose is not itself proof that the semaphore was never released.
/// </summary>
[TestFixture]
public class DecoderWorkerPoolTests
{
    private static readonly string[] ExpectedSequentialExecutionEvents =
    [
        "FirstActionCompleted",
        "FirstWaitForExitEntered",
        "FirstProcessExited",
        "FirstHandleDisposed",
        "SecondAcquiredPermitAndExecuted",
        "SecondHandleDisposed"
    ];

    private MockProcessLauncher _processLauncher = null!;
    private MockJobObjectService _jobObjectService = null!;
    private ControllableTimeProvider _timeProvider = null!;
    private IOptions<DecoderWorkerOptions> _options = null!;
    private DecoderWorkerPool _pool = null!;

    [SetUp]
    public void SetUp()
    {
        _processLauncher = new MockProcessLauncher();
        _jobObjectService = new MockJobObjectService();
        _timeProvider = new ControllableTimeProvider();

        _options = Microsoft.Extensions.Options.Options.Create(new DecoderWorkerOptions
        {
            ExecutablePath = "C:\\fake\\HQSCare.DecoderWorker.exe",
            MaxConcurrentWorkers = 5,
            MaxQueueLength = 10,
            HardTimeout = TimeSpan.FromSeconds(2.0),
            ExitReaperTimeout = TimeSpan.FromMilliseconds(500),
            QueueTimeout = TimeSpan.FromSeconds(1.0) // QueueTimeout (1.0s) < HardTimeout (2.0s) to decouple queue expiry from active watchdog
        });

        _pool = new DecoderWorkerPool(
            _processLauncher,
            _jobObjectService,
            _timeProvider,
            _options,
            NullLogger<DecoderWorkerPool>.Instance);
    }

    [TearDown]
    public void TearDown()
    {
        _pool.Dispose();
    }

    #region UT-DEC-001: Concurrency Ceiling (5 Active Slots)

    /// <summary>
    /// UT-DEC-001 (Normal): DecoderWorkerPool initialized with capacity 5.
    /// 5 concurrent validation requests dispatched to DecoderWorkerPool.ExecuteAsync.
    /// Exactly 5 worker slots leased concurrently (SemaphoreSlim(5, 5) fully utilized);
    /// all 5 requests proceed; zero premature rejection.
    /// SPEC §4 NFR-01, NFR-02.
    /// </summary>
    [Test]
    public async Task ExecuteAsync_WithFiveConcurrentRequests_ShouldLeaseExactlyFiveSlots()
    {
        // Arrange
        var startedTasks = new TaskCompletionSource[5];
        var releaseTasks = new TaskCompletionSource[5];
        var runningTasks = new Task<Result<string>>[5];

        for (var i = 0; i < 5; i++)
        {
            startedTasks[i] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            releaseTasks[i] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            var idx = i;
            runningTasks[i] = _pool.ExecuteAsync<string>(async (handle, stream, ct) =>
            {
                startedTasks[idx].TrySetResult();
                await releaseTasks[idx].Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
                _processLauncher.CompleteProcess(handle.Id, 0);
                return Result.Success("Processed");
            }, CancellationToken.None);
        }

        // Wait for all 5 workers to lease slots and start
        await Task.WhenAll(startedTasks.Select(t => t.Task));

        Assert.Multiple(() =>
        {
            Assert.That(_pool.ActiveSlotCount, Is.EqualTo(5), "All 5 concurrency slots must be leased simultaneously.");
            Assert.That(_processLauncher.SpawnedProcesses.Count, Is.EqualTo(5), "Exactly 5 worker processes spawned.");
            Assert.That(_jobObjectService.AssignedProcesses.Count, Is.EqualTo(5), "All 5 processes assigned to Job Object.");
        });

        // Release all 5 tasks
        for (var i = 0; i < 5; i++)
        {
            releaseTasks[i].TrySetResult();
        }

        var results = await Task.WhenAll(runningTasks);

        Assert.Multiple(() =>
        {
            Assert.That(results.All(r => r.IsSuccess), Is.True, "All 5 concurrent requests must succeed.");
            Assert.That(_pool.ActiveSlotCount, Is.EqualTo(0), "All 5 permits must be returned to pool.");
        });
    }

    #endregion

    #region UT-DEC-002: Bounded Queue Saturation & Expiry Rejection (15 Total Limit)

    /// <summary>
    /// UT-DEC-002 (Boundary): DecoderWorkerPool at full active capacity (5 slots) and bounded queue full (10 waiting requests).
    /// 16th concurrent validation request dispatched to DecoderWorkerPool.ExecuteAsync.
    /// Returns Result.Failure(StorageErrors.DecoderBusy) (maps to HTTP 503 at Api per ERR-25)
    /// immediately without unbounded queue wait; active requests proceed untouched.
    /// SPEC §4 NFR-01, ERR-25.
    /// </summary>
    [Test]
    public async Task ExecuteAsync_WhenQueueExceedsTenWaiters_ShouldRejectImmediatelyWithDecoderBusy()
    {
        // Arrange: Saturate 5 active slots
        var activeStarted = new TaskCompletionSource[5];
        var activeBlock = new TaskCompletionSource();
        var activeTasks = new Task<Result<string>>[5];

        for (var i = 0; i < 5; i++)
        {
            activeStarted[i] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var idx = i;
            activeTasks[i] = _pool.ExecuteAsync<string>(async (handle, stream, ct) =>
            {
                activeStarted[idx].TrySetResult();
                await activeBlock.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
                _processLauncher.CompleteProcess(handle.Id, 0);
                return Result.Success("OK");
            }, CancellationToken.None);
        }

        await Task.WhenAll(activeStarted.Select(t => t.Task));

        // Queue 10 waiters
        var queuedTasks = new List<Task<Result<string>>>();
        for (var i = 0; i < 10; i++)
        {
            var task = _pool.ExecuteAsync<string>(async (handle, stream, ct) =>
            {
                await activeBlock.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
                _processLauncher.CompleteProcess(handle.Id, 0);
                return Result.Success("Queued OK");
            }, CancellationToken.None);
            queuedTasks.Add(task);
        }

        // Act: 16th concurrent request dispatched while pool has 5 active + 10 queued
        var rejectedResult = await _pool.ExecuteAsync<string>((handle, stream, ct) =>
            Task.FromResult(Result.Success("16th")), CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(rejectedResult.IsFailure, Is.True, "16th request must be rejected immediately without waiting.");
            Assert.That(rejectedResult.Error.Code, Is.EqualTo("Storage.DecoderBusy"),
                "Rejection code must be canonical Storage.DecoderBusy for 503 mapping.");
        });

        // Cleanup: unblock active workers
        activeBlock.TrySetResult();
        await Task.WhenAll(activeTasks);
        await Task.WhenAll(queuedTasks);
    }

    /// <summary>
    /// UT-DEC-002 (Expiry Variant): Queued request waiting for available worker slot exceeds QueueTimeout.
    /// Tách biệt queue-expiry oracle bằng QueueTimeout (1.0s) nhỏ hơn HardTimeout (2.0s) theo Review06;
    /// Bounded queue waiter unblocks via timeout and returns Result.Failure(StorageErrors.DecoderBusy) (503).
    /// Active requests proceed untouched mà không bị 2.0s hard watchdog kill.
    /// SPEC §4 NFR-01, ERR-25.
    /// </summary>
    [Test]
    public async Task ExecuteAsync_WhenQueueWaitExpires_ShouldReturnDecoderBusy()
    {
        // Arrange: Custom options with QueueTimeout (1.0s) < HardTimeout (2.0s)
        var customOptions = Microsoft.Extensions.Options.Options.Create(new DecoderWorkerOptions
        {
            ExecutablePath = "C:\\fake\\HQSCare.DecoderWorker.exe",
            MaxConcurrentWorkers = 5,
            MaxQueueLength = 10,
            HardTimeout = TimeSpan.FromSeconds(2.0),
            ExitReaperTimeout = TimeSpan.FromMilliseconds(500),
            QueueTimeout = TimeSpan.FromSeconds(1.0)
        });

        using var pool = new DecoderWorkerPool(
            _processLauncher,
            _jobObjectService,
            _timeProvider,
            customOptions,
            NullLogger<DecoderWorkerPool>.Instance);

        // Saturate 5 active slots
        var activeStarted = new TaskCompletionSource[5];
        var activeBlock = new TaskCompletionSource();
        var activeTasks = new Task<Result<string>>[5];

        for (var i = 0; i < 5; i++)
        {
            activeStarted[i] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var idx = i;
            activeTasks[i] = pool.ExecuteAsync<string>(async (handle, stream, ct) =>
            {
                activeStarted[idx].TrySetResult();
                await activeBlock.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
                _processLauncher.CompleteProcess(handle.Id, 0);
                return Result.Success("ActiveOK");
            }, CancellationToken.None);
        }

        await Task.WhenAll(activeStarted.Select(t => t.Task));

        // Enqueue 1 waiter with CancellationToken.None
        var queuedTask = pool.ExecuteAsync<string>((handle, stream, ct) =>
            Task.FromResult(Result.Success("QueuedDone")), CancellationToken.None);

        // Await virtual timer armed for queue timeout before advancing virtual clock
        await _timeProvider.WaitForTimerArmedAsync(TimeSpan.FromSeconds(1.0));

        // Act: Advance virtual clock past QueueTimeout (1.0s) but BEFORE HardTimeout (2.0s)
        // e.g. 1.1s: queue waiter expires (QueueTimeout reached), while 5 active workers remain alive (1.1s < 2.0s)
        _timeProvider.Advance(TimeSpan.FromSeconds(1.1));

        var queuedResult = await queuedTask;

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(queuedResult.IsFailure, Is.True, "Expired queued request must fail closed.");
            Assert.That(queuedResult.Error.Code, Is.EqualTo("Storage.DecoderBusy"),
                "Queue deadline expiry must return canonical Storage.DecoderBusy (503).");
            Assert.That(pool.ActiveSlotCount, Is.EqualTo(5),
                "Active workers must remain alive and running without premature watchdog kill.");
        });

        // Cleanup
        activeBlock.TrySetResult();
        await Task.WhenAll(activeTasks);
    }

    /// <summary>
    /// UT-DEC-002 (Cancellation Variant): Caller cancels request while waiting in queue.
    /// Cancellation propagates cleanly without leaking permit or crashing pool.
    /// </summary>
    [Test]
    public async Task ExecuteAsync_WhenCallerCancelsWhileQueued_ShouldPropagateCancellationCleanly()
    {
        // Arrange: Saturate 5 active slots
        var activeStarted = new TaskCompletionSource[5];
        var activeBlock = new TaskCompletionSource();
        var activeTasks = new Task<Result<string>>[5];

        for (var i = 0; i < 5; i++)
        {
            activeStarted[i] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var idx = i;
            activeTasks[i] = _pool.ExecuteAsync<string>(async (handle, stream, ct) =>
            {
                activeStarted[idx].TrySetResult();
                await activeBlock.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
                _processLauncher.CompleteProcess(handle.Id, 0);
                return Result.Success("ActiveOK");
            }, CancellationToken.None);
        }

        await Task.WhenAll(activeStarted.Select(t => t.Task));

        using var cts = new CancellationTokenSource();
        var queuedTask = _pool.ExecuteAsync<string>((handle, stream, ct) =>
            Task.FromResult(Result.Success("QueuedDone")), cts.Token);

        // Act: Cancel caller token
        await cts.CancelAsync();

        // Assert: Cancellation propagates as OperationCanceledException
        Assert.That(async () => await queuedTask.WaitAsync(TimeSpan.FromSeconds(5)), Throws.InstanceOf<OperationCanceledException>());

        // Cleanup
        activeBlock.TrySetResult();
        await Task.WhenAll(activeTasks);
    }

    #endregion

    #region UT-DEC-003: Hard 2.0s Startup Watchdog Deadline (Uncooperative Worker)

    /// <summary>
    /// UT-DEC-003 (Abnormal - Uncooperative Worker): Worker process hangs during startup or pipe handshake.
    /// Worker callback completely ignores cancellation token (uncooperative); advance injected BCL TimeProvider.
    /// Hard 2.0s watchdog triggers independently; supervisor calls Kill(entireProcessTree: true);
    /// returns Result.Failure with CareTask.PhotoAttachment.DecodeTimeout (400 Bad Request via Error.Validation).
    /// SPEC §3.2 PHOTO-03, §4 NFR-02, ERR-13.
    /// </summary>
    [Test]
    public async Task ExecuteAsync_WhenWorkerHangsExceeding2Seconds_ShouldKillAndReturnDecodeTimeout()
    {
        // Arrange: Uncooperative worker callback that does NOT pass ct and never completes
        var workerHanged = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var uncooperativeHang = new TaskCompletionSource();

        var executeTask = _pool.ExecuteAsync<string>(async (handle, stream, ct) =>
        {
            workerHanged.TrySetResult();
            // Completely uncooperative: awaits uncooperativeHang ignoring ct
            await uncooperativeHang.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
            return Result.Success("NeverReached");
        }, CancellationToken.None);

        await workerHanged.Task;

        // Act: Advance fake clock by 2.1 seconds to trigger hard 2.0s watchdog
        try
        {
            _timeProvider.Advance(TimeSpan.FromSeconds(2.1));
            var result = await executeTask;

            Assert.Multiple(() =>
            {
                Assert.That(result.IsFailure, Is.True, "Hanged worker must result in failure.");
                Assert.That(result.Error.Code, Is.EqualTo("CareTask.PhotoAttachment.DecodeTimeout"),
                    "Hard 2.0s deadline timeout must return CareTask.PhotoAttachment.DecodeTimeout.");
                Assert.That(_processLauncher.SpawnedProcesses.Count, Is.EqualTo(1));
                Assert.That(_processLauncher.SpawnedProcesses[0].KillCalled, Is.True,
                    "Supervisor must invoke Kill(entireProcessTree: true) on hanging worker.");
                Assert.That(_processLauncher.SpawnedProcesses[0].KillEntireProcessTree, Is.True);
                Assert.That(_pool.ActiveSlotCount, Is.EqualTo(0), "The reaper must claim the active slot.");
                Assert.That(_pool.QuarantineCount, Is.EqualTo(1),
                    "Uncooperative active slot must be quarantined (ERR-32).");
                Assert.That(_pool.AvailablePermitCount, Is.EqualTo(4),
                    "Confirmed process exit alone must not release a permit while the action remains unconfirmed.");
                Assert.That(_processLauncher.SpawnedProcesses[0].DisposeCount, Is.EqualTo(0),
                    "Process wrapper must NOT be disposed while uncooperative action still holds UsageCount.");
                Assert.That(_jobObjectService.CloseHandleCallCount, Is.EqualTo(0),
                    "Job handle must NOT be closed while uncooperative action still holds UsageCount.");
            });

            uncooperativeHang.TrySetResult();
            await _processLauncher.SpawnedProcesses[0].DisposeTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Multiple(() =>
            {
                Assert.That(_processLauncher.SpawnedProcesses[0].DisposeCount, Is.EqualTo(1),
                    "Process wrapper must be disposed once after uncooperative action drains UsageCount.");
                Assert.That(_jobObjectService.CloseHandleCallCount, Is.EqualTo(1),
                    "Job handle must be closed once after uncooperative action drains UsageCount.");
            });
        }
        finally
        {
            uncooperativeHang.TrySetResult();
        }
    }

    /// <summary>
    /// UT-DEC-003 (Startup Failure Variant): Process launcher fails to start worker process.
    /// Supervisor catches startup failure, ensures zero leaked slots, and fails closed with CareTask.PhotoAttachment.DecodeFailed.
    /// </summary>
    [Test]
    public async Task ExecuteAsync_WhenProcessStartupFails_ShouldFailClosedAndReleasePermit()
    {
        // Arrange
        _processLauncher.ShouldFailStartup = true;

        // Act
        var result = await _pool.ExecuteAsync<string>((handle, stream, ct) =>
            Task.FromResult(Result.Success("NeverExecuted")), CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo("CareTask.PhotoAttachment.DecodeFailed"));
            Assert.That(_pool.ActiveSlotCount, Is.EqualTo(0), "Failed startup must leave no active slot.");
            Assert.That(_pool.AvailablePermitCount, Is.EqualTo(5),
                "Confirmed startup failure and successful Job closure must return the pending permit.");
        });
    }

    /// <summary>
    /// UT-DEC-003 (Pending Slot &amp; Late Process Return Variant): Process startup delays past the 2.0s hard watchdog deadline.
    /// Supervisor claims pending slot under _stateLock, marks in-flight lease AbortedByTimeout, and returns DecodeTimeout.
    /// Observes termination/disposal attempts for the late process and retention of the aborted startup permit.
    /// UNVERIFIED: cleanup outside _stateLock, launch-lease ownership transfer and static tracker rooting/consumer
    /// require production observation seams; these mock outcomes do not prove native cleanup.
    /// HOW §2 Bước 3, review19.
    /// </summary>
    [Test]
    public async Task ExecuteAsync_WhenStartupExceedsWatchdogDeadline_ShouldAbortPendingSlotAndCleanUpLateProcessOutsideLock()
    {
        // Arrange: Use ManualResetEventSlim barrier to simulate Win32 CreateProcessW hanging past 2.0s watchdog
        using var startDelayBarrier = new ManualResetEventSlim(false);
        _processLauncher.StartBarrier = startDelayBarrier;

        MockProcessHandle? spawnedLateProc = null;
        var lateProcSpawnedTcs = new TaskCompletionSource<MockProcessHandle>(TaskCreationOptions.RunContinuationsAsynchronously);
        _processLauncher.CustomSpawner = (exe, args) =>
        {
            spawnedLateProc = new MockProcessHandle(1099, exe, args);
            lateProcSpawnedTcs.TrySetResult(spawnedLateProc);
            return spawnedLateProc;
        };

        try
        {
            // Act 1: Dispatch execution request on thread pool so Start can wait on barrier
            var executeTask = Task.Run(() => _pool.ExecuteAsync<string>((handle, stream, ct) =>
                Task.FromResult(Result.Success("NeverExecuted")), CancellationToken.None));

            // Await launcher entering Start
            await _processLauncher.StartEnteredTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            // Advance fake time past 2.0s hard watchdog deadline
            _timeProvider.Advance(TimeSpan.FromSeconds(2.1));

            var result = await executeTask;

            // Assert Step 1: Watchdog triggers and returns DecodeTimeout while process creation is still pending
            Assert.Multiple(() =>
            {
                Assert.That(result.IsFailure, Is.True);
                Assert.That(result.Error.Code, Is.EqualTo("CareTask.PhotoAttachment.DecodeTimeout"),
                    "Hard 2.0s watchdog must trigger and return DecodeTimeout for pending slot.");
                Assert.That(_pool.ActiveSlotCount, Is.EqualTo(0),
                    "Active slot count must be 0 once watchdog completes reap/abort.");
            });

            // Act 2: Release start barrier so late process returns to supervisor
            startDelayBarrier.Set();

            // Await deterministic process creation and subsequent cleanup completion
            var lateProc = await lateProcSpawnedTcs.Task;
            await lateProc.DisposeTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            // Assert Step 2: Late process was cleaned up (Kill and Dispose invoked) without corrupting pool state
            Assert.Multiple(() =>
            {
                Assert.That(lateProc.KillCalled, Is.True,
                    "Late-arriving process must be terminated via Kill.");
                Assert.That(lateProc.DisposeCount, Is.EqualTo(1),
                    "The late process wrapper must be disposed once by its cleanup owner.");
                Assert.That(_pool.ActiveSlotCount, Is.EqualTo(0),
                    "Pool active slots must remain 0 after late arrival cleanup.");
                Assert.That(_pool.QuarantineCount, Is.EqualTo(1),
                    "Aborted pending slot must be quarantined (ERR-32).");
                Assert.That(_pool.AvailablePermitCount, Is.EqualTo(4),
                    "Permit for aborted pending slot must be withheld in quarantine.");
            });
        }
        finally
        {
            startDelayBarrier.Set();
        }
    }

    /// <summary>
    /// UT-DEC-003 (Late Return After Pool Shutdown Variant): Pool is disposed while process launcher is in-flight.
    /// Observes a failed request and single termination/disposal attempts for a late process after shutdown.
    /// UNVERIFIED: launch-lease state, cleanup outside _stateLock and static tracker transfer/root/consumer
    /// require production observation seams and are not proved by the process double.
    /// HOW §2 Bước 3, review19.
    /// </summary>
    [Test]
    public async Task ExecuteAsync_WhenPoolDisposedWhileProcessStarting_ShouldCleanUpLateProcessUnderSingleOwnerRule()
    {
        // Arrange
        var testPoolOptions = Microsoft.Extensions.Options.Options.Create(new DecoderWorkerOptions
        {
            ExecutablePath = "C:\\fake\\HQSCare.DecoderWorker.exe",
            MaxConcurrentWorkers = 1,
            MaxQueueLength = 2,
            HardTimeout = TimeSpan.FromSeconds(2.0),
            ExitReaperTimeout = TimeSpan.FromMilliseconds(500),
            QueueTimeout = TimeSpan.FromSeconds(1.0)
        });

        var testLauncher = new MockProcessLauncher();
        using var startDelayBarrier = new ManualResetEventSlim(false);
        testLauncher.StartBarrier = startDelayBarrier;

        MockProcessHandle? lateProc = null;
        var lateProcSpawnedTcs = new TaskCompletionSource<MockProcessHandle>(TaskCreationOptions.RunContinuationsAsynchronously);
        testLauncher.CustomSpawner = (exe, args) =>
        {
            lateProc = new MockProcessHandle(1088, exe, args);
            lateProcSpawnedTcs.TrySetResult(lateProc);
            return lateProc;
        };

        var pool = new DecoderWorkerPool(
            testLauncher,
            _jobObjectService,
            _timeProvider,
            testPoolOptions,
            NullLogger<DecoderWorkerPool>.Instance);

        try
        {
            // Act 1: Dispatch execution and await launcher entering Start
            var executeTask = Task.Run(() => pool.ExecuteAsync<string>((handle, stream, ct) =>
                Task.FromResult(Result.Success("ShouldNotRun")), CancellationToken.None));

            await testLauncher.StartEnteredTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            // Act 2: Dispose pool while startup is in-flight
            pool.Dispose();

            // Act 3: Release start barrier allowing late process to return
            startDelayBarrier.Set();

            var result = await executeTask;
            var spawnedLate = await lateProcSpawnedTcs.Task;
            await spawnedLate.DisposeTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            // Assert: Late process is terminated and cleaned up safely without leaking or throwing
            Assert.Multiple(() =>
            {
                Assert.That(result.IsFailure, Is.True);
                Assert.That(spawnedLate.KillCalled, Is.True, "Late process returning after Dispose must be killed.");
                Assert.That(spawnedLate.DisposeCount, Is.EqualTo(1), "The late process wrapper must have one cleanup owner.");
                Assert.That(pool.ActiveSlotCount, Is.EqualTo(0), "Late startup must not publish into a disposed pool.");
                Assert.That(pool.AvailablePermitCount, Is.EqualTo(0), "Shutdown must not release a late startup permit.");
            });
        }
        finally
        {
            startDelayBarrier.Set();
            pool.Dispose();
        }
    }

    #endregion

    #region UT-DEC-004: Terminate-Wait-Reap Protocol & Strict Reap Order

    /// <summary>
    /// UT-DEC-004 (Normal): Single-request worker successfully processes image and sends valid response.
    /// Worker finishes response; supervisor executes terminate-wait-reap protocol;
    /// mock process confirms HasExited = true within 500ms reaper window.
    /// Dùng pool test riêng capacity 1 để bão hòa toàn bộ capacity khi request 1 chạy (không đổi mặc định production 5);
    /// mỗi request double độc lập và sở hữu PID riêng.
    /// Dùng TCS barrier để chứng minh permit CHƯA được giải phóng khi process chưa thoát và handle chưa dispose.
    /// Worker process handle is closed and reaped; active permit is released to semaphore
    /// strictly AFTER exit confirmed and handle closed; slot becomes available for next request.
    /// SPEC §4 NFR-02.
    /// </summary>
    [Test]
    public async Task ExecuteAsync_OnSuccessfulResponse_ShouldReapProcessAndReleasePermitInStrictOrder()
    {
        // Arrange: Pool test riêng với capacity 1 để bão hòa toàn bộ capacity khi request 1 chạy
        var singleSlotOptions = Microsoft.Extensions.Options.Options.Create(new DecoderWorkerOptions
        {
            ExecutablePath = "C:\\fake\\HQSCare.DecoderWorker.exe",
            MaxConcurrentWorkers = 1,
            MaxQueueLength = 10,
            HardTimeout = TimeSpan.FromSeconds(2.0),
            ExitReaperTimeout = TimeSpan.FromMilliseconds(500),
            QueueTimeout = TimeSpan.FromSeconds(1.0)
        });

        using var singleSlotPool = new DecoderWorkerPool(
            _processLauncher,
            _jobObjectService,
            _timeProvider,
            singleSlotOptions,
            NullLogger<DecoderWorkerPool>.Instance);

        var executionEvents = new List<string>();
        var firstExitBarrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        MockProcessHandle? firstProc = null;
        MockProcessHandle? secondProc = null;

        _processLauncher.CustomSpawner = (exe, args) =>
        {
            if (firstProc == null)
            {
                firstProc = new MockProcessHandle(1001, exe, args)
                {
                    AutoCompleteOnWaitForExit = false, // Hold exit until test releases barrier
                    ExitCompletionBarrier = firstExitBarrier
                };
                firstProc.OnDisposeAction = () => executionEvents.Add("FirstHandleDisposed");
                return firstProc;
            }

            secondProc = new MockProcessHandle(1002, exe, args)
            {
                AutoCompleteOnWaitForExit = true
            };
            secondProc.OnDisposeAction = () => executionEvents.Add("SecondHandleDisposed");
            return secondProc;
        };

        // Act: Execute first worker request
        var firstExecuteTask = singleSlotPool.ExecuteAsync<string>((handle, stream, ct) =>
        {
            executionEvents.Add("FirstActionCompleted");
            return Task.FromResult(Result.Success("FirstResult"));
        }, CancellationToken.None);

        // Observe process creation before dereferencing a handle published by asynchronous startup.
        await _processLauncher.ProcessSpawnedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await firstProc!.WaitForExitEnteredTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        executionEvents.Add("FirstWaitForExitEntered");

        // Assert strictly that permit is NOT released while first process has not exited and handle is not disposed
        Assert.Multiple(() =>
        {
            Assert.That(firstProc.HasExited, Is.False,
                "First process must NOT have confirmed exit yet while exit barrier is unreleased.");
            Assert.That(singleSlotPool.AvailablePermitCount, Is.EqualTo(0),
                "Permit must NOT be released back to semaphore before exit confirmation.");
            Assert.That(firstProc.DisposeCount, Is.EqualTo(0),
                "Handle must NOT be disposed before process exits.");
        });

        // Enqueue second request while first worker has completed action but NOT exited.
        // Because capacity is 1, second request must be blocked in queue and CANNOT acquire permit yet.
        var secondExecuteTask = singleSlotPool.ExecuteAsync<string>((handle, stream, ct) =>
        {
            executionEvents.Add("SecondAcquiredPermitAndExecuted");
            return Task.FromResult(Result.Success("SecondResult"));
        }, CancellationToken.None);

        // Release first exit barrier: first process confirms exit
        executionEvents.Add("FirstProcessExited");
        firstExitBarrier.TrySetResult();

        var firstResult = await firstExecuteTask;
        var secondResult = await secondExecuteTask;

        // Assert strict reap ordering and final states
        Assert.Multiple(() =>
        {
            Assert.That(firstResult.IsSuccess, Is.True);
            Assert.That(firstResult.Value, Is.EqualTo("FirstResult"));
            Assert.That(secondResult.IsSuccess, Is.True);
            Assert.That(secondResult.Value, Is.EqualTo("SecondResult"));

            Assert.That(firstProc.Id, Is.EqualTo(1001));
            Assert.That(secondProc, Is.Not.Null);
            Assert.That(secondProc!.Id, Is.EqualTo(1002),
                "Second request must spawn an independent process with its own PID.");

            Assert.That(executionEvents, Is.EqualTo(ExpectedSequentialExecutionEvents),
                "Reap order must strictly enforce: ActionCompleted -> WaitForExitEntered -> ProcessExited -> HandleDisposed -> NextWaiterAcquiredPermit -> NextHandleDisposed.");

            Assert.That(singleSlotPool.ActiveSlotCount, Is.EqualTo(0), "All permits must be released back to pool.");
            Assert.That(singleSlotPool.AvailablePermitCount, Is.EqualTo(1), "Capacity 1 pool must have 1 available permit after all tasks complete.");
            Assert.That(firstProc.HasExited, Is.True, "First process must be confirmed exited.");
            Assert.That(firstProc.DisposeCount, Is.EqualTo(1), "First process handle must be disposed exactly once.");
            Assert.That(secondProc.HasExited, Is.True, "Second process must be confirmed exited.");
            Assert.That(secondProc.DisposeCount, Is.EqualTo(1), "Second process handle must be disposed exactly once.");
            Assert.That(singleSlotPool.QuarantineCount, Is.EqualTo(0), "No slot must be quarantined on normal exit.");
            Assert.That(_jobObjectService.ClosedHandles, Has.Count.EqualTo(2),
                "Each of the two independent workers must have exactly one Job handle close attempt.");
            Assert.That(_jobObjectService.ClosedHandles.Distinct().Count(), Is.EqualTo(2),
                "The two workers must not share or double-close a Job handle.");
        });
    }

    /// <summary>
    /// UT-DEC-004 (Error Cleanup Variant): Action callback throws unexpected exception.
    /// Supervisor kills worker, waits for exit, disposes handle, and returns permit to semaphore.
    /// </summary>
    [Test]
    public async Task ExecuteAsync_WhenActionThrows_ShouldKillReapAndReleasePermit()
    {
        // Act
        var result = await _pool.ExecuteAsync<string>((handle, stream, ct) =>
            throw new InvalidOperationException("Simulated unexpected pipe crash."), CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo("CareTask.PhotoAttachment.DecodeFailed"));
            Assert.That(_pool.ActiveSlotCount, Is.EqualTo(0), "The failed action must leave no active slot.");
            Assert.That(_pool.AvailablePermitCount, Is.EqualTo(5),
                "A stopped action, confirmed exit and successful handle cleanup must return the permit.");
            Assert.That(_processLauncher.SpawnedProcesses.Count, Is.EqualTo(1));
            Assert.That(_processLauncher.SpawnedProcesses[0].KillCalled, Is.True,
                "Worker must be killed on action exception.");
            Assert.That(_processLauncher.SpawnedProcesses[0].DisposeCount, Is.GreaterThan(0),
                "Process handle must be disposed on action exception.");
        });
    }

    #endregion

    #region UT-DEC-005: Exit Unconfirmed Slot Quarantine Safety & Capacity Bounds (ERR-32, NFR-01)

    /// <summary>
    /// UT-DEC-005 (Abnormal): Worker process hangs on exit and fails to terminate within 500ms reaper window.
    /// Mock process handle simulates unconfirmed exit (HasExited == false) exceeding 500ms reaper timeout.
    /// Slot is moved to quarantine list; permit is withheld (never released back to semaphore) per ERR-32;
    /// total available capacity permanently drops from 5 to 4; pool does not respawn past remaining capacity.
    /// Bounded queue waiters unblock via queue expiry with Storage.DecoderBusy (503) or caller cancellation cleanly.
    /// SPEC §4 NFR-01, NFR-02, ERR-32.
    /// </summary>
    [Test]
    public async Task ExecuteAsync_WhenWorkerExitFailsToConfirmWithin500Ms_ShouldQuarantineSlotAndEnforceCapacityBounds()
    {
        // Arrange: Worker simulates exit hang exceeding 500ms
        MockProcessHandle? hangingProc = null;
        _processLauncher.CustomSpawner = (exe, args) =>
        {
            hangingProc = new MockProcessHandle(999, exe, args)
            {
                SimulateExitHang = true // HasExited stays false even after Kill
            };
            return hangingProc;
        };

        // Act 1: Execute request that finishes action but hangs on process exit
        var executeTask = _pool.ExecuteAsync<string>((handle, stream, ct) =>
        {
            return Task.FromResult(Result.Success("PayloadSent"));
        }, CancellationToken.None);

        // Observe asynchronous startup before waiting for reaper entry.
        await _processLauncher.ProcessSpawnedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await hangingProc!.WaitForExitEnteredTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // Await virtual timer armed for 500ms reaper timeout before advancing virtual clock
        await _timeProvider.WaitForTimerArmedAsync(TimeSpan.FromMilliseconds(500));

        // Advance clock past 500ms exit reaper deadline
        _timeProvider.Advance(TimeSpan.FromMilliseconds(600));

        var result = await executeTask;

        // Assert Quarantine & Withheld Permit
        Assert.Multiple(() =>
        {
            Assert.That(_pool.QuarantineCount, Is.EqualTo(1),
                "Unconfirmed exit must move slot into quarantine list (ERR-32).");
            Assert.That(_pool.AvailablePermitCount, Is.EqualTo(4),
                "Permit for quarantined slot must be withheld and never released back to pool.");
        });

        // Act 2: Verify capacity bounds under quarantine (now max 4 active permits)
        _processLauncher.CustomSpawner = null; // restore normal spawner for remaining requests

        var startedTasks = new TaskCompletionSource[4];
        var blockTcs = new TaskCompletionSource();
        var fourTasks = new Task<Result<string>>[4];

        for (var i = 0; i < 4; i++)
        {
            startedTasks[i] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var idx = i;
            fourTasks[i] = _pool.ExecuteAsync<string>(async (handle, stream, ct) =>
            {
                startedTasks[idx].TrySetResult();
                await blockTcs.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
                _processLauncher.CompleteProcess(handle.Id, 0);
                return Result.Success("OK");
            }, CancellationToken.None);
        }

        await Task.WhenAll(startedTasks.Select(t => t.Task));

        Assert.That(_pool.ActiveSlotCount, Is.EqualTo(4),
            "Pool with 1 quarantined slot can now lease at most 4 active slots concurrently.");

        // Act 3: Enqueue 1 waiter while all 4 remaining slots are leased, then advance past QueueTimeout (1.0s)
        var queuedWaiter = _pool.ExecuteAsync<string>((handle, stream, ct) =>
            Task.FromResult(Result.Success("Queued")), CancellationToken.None);

        _timeProvider.Advance(TimeSpan.FromSeconds(1.1));

        var queuedResult = await queuedWaiter;

        Assert.Multiple(() =>
        {
            Assert.That(queuedResult.IsFailure, Is.True, "Queued waiter must fail closed on queue expiry.");
            Assert.That(queuedResult.Error.Code, Is.EqualTo("Storage.DecoderBusy"),
                "Queued waiter unblocks via queue deadline expiry with Storage.DecoderBusy (503).");
        });

        // Cleanup
        blockTcs.TrySetResult();
        await Task.WhenAll(fourTasks);
    }

    /// <summary>
    /// UT-DEC-005 (Native CloseHandle False Variant): Win32 CloseHandle returns false during reap.
    /// Supervisor observes bool return value (false), detects closure failure, does NOT retry raw handle
    /// (preventing Win32 handle recycling hazard), withholds permit, increments quarantine count (ERR-32),
    /// and ensures active slot count decrements cleanly.
    /// HOW §2 Bước 3, review19.
    /// </summary>
    [Test]
    public async Task ExecuteAsync_WhenJobObjectCloseReturnsFalse_ShouldWithholdPermitAndNotRetryRawHandle()
    {
        // Arrange: Configure MockJobObjectService to return false on CloseHandle
        _jobObjectService.ShouldFailClose = true;

        // Act: Execute worker request that completes its action
        var result = await _pool.ExecuteAsync<string>((handle, stream, ct) =>
        {
            _processLauncher.CompleteProcess(handle.Id, 0);
            return Task.FromResult(Result.Success("SuccessPayload"));
        }, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True, "Worker payload was processed successfully.");
            Assert.That(_jobObjectService.CloseHandleCallCount, Is.EqualTo(1),
                "CloseHandle must be called exactly once; supervisor must NOT retry raw handle (prevent handle recycling hazard).");
            Assert.That(_pool.QuarantineCount, Is.EqualTo(1),
                "Failed native handle closure must increment quarantine count (ERR-32).");
            Assert.That(_pool.AvailablePermitCount, Is.EqualTo(4),
                "Permit must be withheld in quarantine and NOT released to semaphore when native closure fails.");
            Assert.That(_pool.ActiveSlotCount, Is.EqualTo(0),
                "Active slot count must decrement cleanly after reap completes.");
        });
    }

    /// <summary>
    /// UT-DEC-005 (Native CloseHandle Exception Variant): Win32 CloseHandle throws native exception during reap.
    /// Supervisor catches native exception safely, does NOT retry raw handle, withholds permit,
    /// increments quarantine count (ERR-32), and does not crash the host.
    /// HOW §2 Bước 3, review19.
    /// </summary>
    [Test]
    public async Task ExecuteAsync_WhenJobObjectCloseThrowsException_ShouldCatchWithoutCrashingAndWithholdPermit()
    {
        // Arrange: Configure MockJobObjectService to throw on CloseHandle
        _jobObjectService.ShouldThrowOnClose = true;

        // Act
        var result = await _pool.ExecuteAsync<string>((handle, stream, ct) =>
        {
            _processLauncher.CompleteProcess(handle.Id, 0);
            return Task.FromResult(Result.Success("SuccessPayload"));
        }, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True, "Worker payload was processed successfully.");
            Assert.That(_jobObjectService.CloseHandleCallCount, Is.EqualTo(1),
                "CloseHandle must be attempted exactly once without raw retry.");
            Assert.That(_pool.QuarantineCount, Is.EqualTo(1),
                "Exception during native Job Object close must quarantine slot (ERR-32).");
            Assert.That(_pool.AvailablePermitCount, Is.EqualTo(4),
                "Permit must be withheld when native Job Object close throws exception.");
            Assert.That(_pool.ActiveSlotCount, Is.EqualTo(0),
                "Active slot count must decrement cleanly after reap completes.");
        });
    }

    /// <summary>
    /// UT-DEC-005 (Process Wrapper Dispose Fault Variant): Process handle wrapper throws exception on Dispose().
    /// Supervisor catches wrapper Dispose exception safely, withholds permit, increments quarantine count (ERR-32),
    /// and ensures active slot count decrements cleanly without host crash.
    /// HOW §2 Bước 3, review19.
    /// </summary>
    [Test]
    public async Task ExecuteAsync_WhenProcessDisposeThrows_ShouldWithholdPermitAndQuarantineSlot()
    {
        // Arrange: Custom spawner returns process handle that throws on Dispose
        MockProcessHandle? procWithFaultyDispose = null;
        _processLauncher.CustomSpawner = (exe, args) =>
        {
            procWithFaultyDispose = new MockProcessHandle(1077, exe, args)
            {
                ShouldThrowOnDispose = true
            };
            return procWithFaultyDispose;
        };

        // Act
        var result = await _pool.ExecuteAsync<string>((handle, stream, ct) =>
        {
            _processLauncher.CompleteProcess(handle.Id, 0);
            return Task.FromResult(Result.Success("Completed"));
        }, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(procWithFaultyDispose, Is.Not.Null);
            Assert.That(procWithFaultyDispose!.DisposeCount, Is.EqualTo(1),
                "A faulted wrapper must have one disposal attempt before ownership transfer.");
            Assert.That(_pool.QuarantineCount, Is.EqualTo(1),
                "Process wrapper dispose fault must withhold permit and increment quarantine count (ERR-32).");
            Assert.That(_pool.AvailablePermitCount, Is.EqualTo(4),
                "Permit must be withheld when process wrapper dispose throws.");
            Assert.That(_pool.ActiveSlotCount, Is.EqualTo(0),
                "Active slot count must decrement after reap completes.");
        });
    }

    /// <summary>
    /// UT-DEC-005 (Process Kill Fault Variant): Force kill throws exception during reap.
    /// Supervisor catches Kill exception safely, withholds permit (killSucceeded == false),
    /// increments quarantine count (ERR-32), and ensures active slot count decrements cleanly.
    /// HOW §2 Bước 3, review19.
    /// </summary>
    [Test]
    public async Task ExecuteAsync_WhenProcessKillThrows_ShouldWithholdPermitAndQuarantineSlot()
    {
        // Arrange: Worker needs force kill (action throws) and Kill throws
        MockProcessHandle? procWithFaultyKill = null;
        _processLauncher.CustomSpawner = (exe, args) =>
        {
            procWithFaultyKill = new MockProcessHandle(1066, exe, args)
            {
                ShouldThrowOnKill = true
            };
            return procWithFaultyKill;
        };

        // Act
        var result = await _pool.ExecuteAsync<string>((handle, stream, ct) =>
            throw new InvalidOperationException("Action failed requiring force kill."), CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(procWithFaultyKill, Is.Not.Null);
            Assert.That(procWithFaultyKill!.KillCalled, Is.True, "Kill must have been attempted.");
            Assert.That(_pool.QuarantineCount, Is.EqualTo(1),
                "Failed kill must withhold permit and increment quarantine count (ERR-32).");
            Assert.That(_pool.AvailablePermitCount, Is.EqualTo(4),
                "Permit must be withheld when Kill throws exception.");
            Assert.That(_pool.ActiveSlotCount, Is.EqualTo(0));
        });
    }

    /// <summary>
    /// UT-DEC-005 (Pool Dispose with Native Close Failure Variant): Pool is disposed while slots are active,
    /// and native CloseHandle fails or throws.
    /// Supervisor ensures Dispose does not throw unhandled exception, does NOT retry raw handle,
    /// and performs single-attempt closure.
    /// HOW §2 Bước 3, review19.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task Dispose_WhenJobObjectCloseFailsOrThrows_ShouldNotRetryRawHandleAndNotThrow(bool closeThrows)
    {
        // Arrange: Create a pool with an active slot
        var startedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blockTcs = new TaskCompletionSource();

        var executeTask = Task.Run(() => _pool.ExecuteAsync<string>(async (handle, stream, ct) =>
        {
            startedTcs.TrySetResult();
            await blockTcs.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
            return Result.Success("OK");
        }, CancellationToken.None));

        await startedTcs.Task;

        _jobObjectService.ShouldFailClose = !closeThrows;
        _jobObjectService.ShouldThrowOnClose = closeThrows;

        try
        {
            Assert.DoesNotThrow(() => _pool.Dispose(),
                "Dispose must not throw when native CloseHandle returns false or throws.");
        }
        finally
        {
            blockTcs.TrySetResult();
            await executeTask;
        }

        // Observe both shutdown and the resumed reaper before checking for duplicate attempts.
        Assert.Multiple(() =>
        {
            Assert.That(_jobObjectService.CloseHandleCallCount, Is.EqualTo(1),
                "The single Job handle must receive exactly one close attempt across shutdown and reap.");
            Assert.That(_jobObjectService.ClosedHandles, Has.Count.EqualTo(1));
            Assert.That(_processLauncher.SpawnedProcesses[0].DisposeCount, Is.EqualTo(1),
                "Shutdown and the resumed reaper must not dispose the same process wrapper twice.");
        });
    }

    /// <summary>
    /// UT-DEC-005 (Disposed During Reap Variant): Pool is disposed while reaper is waiting for process exit.
    /// When process exits, supervisor detects _disposed under _stateLock; does NOT release permit to semaphore,
    /// does NOT double-close Job Object handle, and preserves single-owner cleanup rule.
    /// HOW §2 Bước 3, review19.
    /// </summary>
    [Test]
    public async Task ExecuteAsync_WhenPoolDisposedDuringReap_ShouldNotReleasePermitOrDoubleClose()
    {
        // Arrange: Process exit is held by barrier
        var exitBarrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        MockProcessHandle? testProc = null;

        _processLauncher.CustomSpawner = (exe, args) =>
        {
            testProc = new MockProcessHandle(1055, exe, args)
            {
                AutoCompleteOnWaitForExit = false,
                ExitCompletionBarrier = exitBarrier
            };
            return testProc;
        };

        try
        {
            // Act 1: Execute request and wait for supervisor to enter WaitForExitAsync
            var executeTask = _pool.ExecuteAsync<string>((handle, stream, ct) =>
                Task.FromResult(Result.Success("Result")), CancellationToken.None);

            await _processLauncher.ProcessSpawnedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await testProc!.WaitForExitEnteredTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

            // Act 2: Dispose pool while reaper is waiting for exit
            _pool.Dispose();

            // Act 3: Release exit barrier
            exitBarrier.TrySetResult();

            var result = await executeTask;

            // Assert
            Assert.Multiple(() =>
            {
                Assert.That(testProc.HasExited, Is.True);
                Assert.That(_pool.AvailablePermitCount, Is.EqualTo(0),
                    "Disposed pool must have 0 available permits.");

                // Verify no double-close on Job Handle
                Assert.That(_jobObjectService.ClosedHandles, Has.Count.EqualTo(1),
                    "The claimed Job handle must be closed exactly once across Dispose and reap.");
                Assert.That(testProc.DisposeCount, Is.EqualTo(1),
                    "Dispose must not reclaim a process wrapper already owned by the reaper.");
            });
        }
        finally
        {
            exitBarrier.TrySetResult();
        }
    }

    /// <summary>
    /// UT-DEC-005 (Shutdown Exit Proof Variant - Review 21 Finding 1):
    /// Pool is disposed with an active process whose exit cannot be confirmed (HasExited == false).
    /// Supervisor must NOT dispose process wrapper before exit proof (preventing orphaned unmonitored process);
    /// wrapper DisposeCount must remain 0; process must be transferred to InternalStaticUnconfirmedTracker.
    /// </summary>
    [Test]
    public async Task Dispose_WhenProcessExitUnconfirmed_ShouldNotDisposeWrapperAndTransferToTracker()
    {
        // Arrange: Process simulates exit hang
        MockProcessHandle? hangingProc = null;
        _processLauncher.CustomSpawner = (exe, args) =>
        {
            hangingProc = new MockProcessHandle(1095, exe, args)
            {
                SimulateExitHang = true // HasExited stays false even after Kill
            };
            return hangingProc;
        };

        var startedTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var blockTcs = new TaskCompletionSource();

        var executeTask = Task.Run(() => _pool.ExecuteAsync<string>(async (handle, stream, ct) =>
        {
            startedTcs.TrySetResult();
            await blockTcs.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
            return Result.Success("OK");
        }, CancellationToken.None));

        await startedTcs.Task;
        await _processLauncher.ProcessSpawnedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5));

        // Act: Dispose pool while process is running and will hang on exit
        _pool.Dispose();
        blockTcs.TrySetResult();
        await executeTask;

        // Assert: Wrapper must NOT be disposed without exit proof, and must be in tracker
        Assert.Multiple(() =>
        {
            Assert.That(hangingProc, Is.Not.Null);
            Assert.That(hangingProc!.KillCalled, Is.True, "Kill must be invoked on shutdown.");
            Assert.That(hangingProc.DisposeCount, Is.EqualTo(0),
                "Process wrapper must NOT be disposed before exit proof (Finding 1).");
            Assert.That(InternalStaticUnconfirmedTracker.UnconfirmedProcessesCount, Is.GreaterThanOrEqualTo(1),
                "Unconfirmed process must be transferred to static tracker.");
        });
    }

    /// <summary>
    /// UT-DEC-005 (Shutdown Handshake Race Variant - Review 21 Finding 2):
    /// Pool is disposed after process publication / assignment before action starts.
    /// Supervisor must enforce claim-before-use handshake: execution must detect shutdown/reap,
    /// abort without calling action callback, and never invoke action on a closed/disposed handle.
    /// </summary>
    [Test]
    public async Task ExecuteAsync_WhenPoolDisposedBeforeActionStarts_ShouldNotInvokeActionCallback()
    {
        // Arrange: Action execution tracker & precise boundary pause hook
        var actionExecuted = false;
        var beforeActionEnteredTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var beforeActionBarrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _pool.BeforeActionStartHook = async _ =>
        {
            beforeActionEnteredTcs.TrySetResult();
            await beforeActionBarrier.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
        };

        // Act: Start execution
        var executeTask = Task.Run(() => _pool.ExecuteAsync<string>((handle, stream, ct) =>
        {
            actionExecuted = true;
            return Task.FromResult(Result.Success("ShouldNotRun"));
        }, CancellationToken.None));

        // Await until execution has reached the exact boundary right before action starts
        await beforeActionEnteredTcs.Task;

        // Dispose pool while execution is paused before action starts
        _pool.Dispose();

        // Release the barrier to let execution proceed and observe the shutdown state
        beforeActionBarrier.TrySetResult();

        var result = await executeTask;

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True, "Execution must fail when pool is disposed.");
            Assert.That(actionExecuted, Is.False,
                "Action callback must NOT be invoked when pool is disposed before action starts (Finding 2).");
            Assert.That(_pool.ActiveSlotCount, Is.EqualTo(0));
        });
    }

    /// <summary>
    /// UT-DEC-005 (Static Tracker Root Retention &amp; Consumer Loop - Review 21 Finding 4):
    /// Verifies InternalStaticUnconfirmedTracker keeps processes rooted without catch-drop liability;
    /// when process exits, tracker monitoring pass disposes it cleanly; tombstones are recorded without raw retry.
    /// </summary>
    [Test]
    public void InternalStaticUnconfirmedTracker_ShouldKeepProcessesRootedUntilConfirmedExit()
    {
        // Arrange: Test process handle with explicit exit barrier so Kill does not mark HasExited = true
        var proc = new MockProcessHandle(1099, "fake", "args")
        {
            AutoCompleteOnWaitForExit = false,
            ExitCompletionBarrier = new TaskCompletionSource()
        };

        var initialCount = InternalStaticUnconfirmedTracker.UnconfirmedProcessesCount;

        // Act 1: Track process while still running
        InternalStaticUnconfirmedTracker.TrackProcess(proc);

        Assert.That(InternalStaticUnconfirmedTracker.IsProcessTracked(proc), Is.True,
            "Process identity must be tracked directly in static tracker.");
        Assert.That(InternalStaticUnconfirmedTracker.UnconfirmedProcessesCount, Is.EqualTo(initialCount + 1),
            "Process must be immediately rooted in static tracker.");

        // Monitoring pass while proc is not exited must NOT remove it (no catch-drop)
        InternalStaticUnconfirmedTracker.TriggerMonitoringPass();
        Assert.That(InternalStaticUnconfirmedTracker.IsProcessTracked(proc), Is.True,
            "Process identity must remain tracked after monitoring pass.");
        Assert.That(InternalStaticUnconfirmedTracker.UnconfirmedProcessesCount, Is.EqualTo(initialCount + 1),
            "Unconfirmed process must remain rooted after monitoring pass (Finding 4).");
        Assert.That(proc.DisposeCount, Is.EqualTo(0), "Process must not be disposed while HasExited is false.");

        // Act 2: Process confirms exit
        proc.CompleteExit(0);
        InternalStaticUnconfirmedTracker.TriggerMonitoringPass();

        Assert.That(proc.DisposeCount, Is.EqualTo(1),
            "Once confirmed exited, tracker monitoring pass must dispose wrapper.");
        Assert.That(InternalStaticUnconfirmedTracker.IsProcessTracked(proc), Is.False,
            "Process identity must be removed from tracker after confirmed exit and disposal.");
        Assert.That(InternalStaticUnconfirmedTracker.UnconfirmedProcessesCount, Is.EqualTo(initialCount),
            "Process must be removed from unconfirmed queue only after successful disposal.");

        // Act 3: Tombstone recording without raw retry
        var initialTombstones = InternalStaticUnconfirmedTracker.UnclosedJobTombstonesCount;
        InternalStaticUnconfirmedTracker.TrackJobTombstone(new IntPtr(0xCAFE));
        Assert.That(InternalStaticUnconfirmedTracker.UnclosedJobTombstonesCount, Is.EqualTo(initialTombstones + 1),
            "Failed job handles must be recorded as tombstones without retry.");
    }

    /// <summary>
    /// Regression (Review 23 Finding 3): If process wrapper Dispose throws and transferring to _faultedWrappers throws,
    /// tracker must NOT remove process handle from _unconfirmedProcesses (no catch-drop).
    /// Root liability must be retained until confirmed disposal or successful transfer.
    /// </summary>
    [Test]
    public void InternalStaticUnconfirmedTracker_WhenFaultedWrapperTransferThrows_MustRetainRootLiabilityInUnconfirmedProcesses()
    {
        // Arrange
        var proc = new MockProcessHandle(1100, "fake", "args")
        {
            HasExited = true,
            ShouldThrowOnDispose = true
        };

        var initialCount = InternalStaticUnconfirmedTracker.UnconfirmedProcessesCount;
        var initialFaultedCount = InternalStaticUnconfirmedTracker.FaultedWrappersCount;

        InternalStaticUnconfirmedTracker.TrackProcess(proc);
        Assert.That(InternalStaticUnconfirmedTracker.UnconfirmedProcessesCount, Is.EqualTo(initialCount + 1));

        // Act 1: Simulate transfer failure when adding to _faultedWrappers
        InternalStaticUnconfirmedTracker.BeforeFaultedWrapperAddHook = _ => throw new InvalidOperationException("Simulated allocation failure.");

        try
        {
            Assert.Throws<InvalidOperationException>(() => InternalStaticUnconfirmedTracker.TriggerMonitoringPass());

            // Assert 1: Even though Dispose threw and transfer threw, process MUST remain in _unconfirmedProcesses
            Assert.That(InternalStaticUnconfirmedTracker.IsProcessTracked(proc), Is.True,
                "Process must remain rooted in _unconfirmedProcesses when faulted wrapper transfer throws (no catch-drop).");
            Assert.That(InternalStaticUnconfirmedTracker.UnconfirmedProcessesCount, Is.EqualTo(initialCount + 1),
                "Unconfirmed process count must not decrement on transfer failure.");
            Assert.That(InternalStaticUnconfirmedTracker.FaultedWrappersCount, Is.EqualTo(initialFaultedCount),
                "Faulted wrappers count must not increment on failed transfer.");
        }
        finally
        {
            InternalStaticUnconfirmedTracker.BeforeFaultedWrapperAddHook = null;
        }

        // Act 2: Subsequent monitoring pass where transfer succeeds
        InternalStaticUnconfirmedTracker.TriggerMonitoringPass();

        // Assert 2: Once transfer succeeds, process is rooted in _faultedWrappers and removed from _unconfirmedProcesses
        Assert.Multiple(() =>
        {
            Assert.That(InternalStaticUnconfirmedTracker.IsProcessTracked(proc), Is.False,
                "Process must be removed from unconfirmed queue once safely rooted in faulted wrappers.");
            Assert.That(InternalStaticUnconfirmedTracker.UnconfirmedProcessesCount, Is.EqualTo(initialCount),
                "Unconfirmed count must return to baseline after transfer.");
            Assert.That(InternalStaticUnconfirmedTracker.FaultedWrappersCount, Is.EqualTo(initialFaultedCount + 1),
                "Faulted wrappers count must increment once successfully transferred.");
        });
    }

    /// <summary>
    /// Regression (Review 23 Finding 1 / Review 24): When pool is disposed while an action is executing beyond 500ms,
    /// pool must NOT force-close or dispose the active wrapper after 500ms.
    /// Handles must remain open and uncorrupted until usage drops to zero, then close deterministically without Task.Delay.
    /// </summary>
    [Test]
    public async Task Dispose_WhenUsageRemainsActiveBeyond500ms_ShouldNotCloseProcessWrapperUntilUsageDrains()
    {
        // Arrange
        var actionEnteredTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseActionTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        MockProcessHandle? runningHandle = null;

        var executeTask = _pool.ExecuteAsync<string>(async (handle, stream, ct) =>
        {
            runningHandle = (MockProcessHandle)handle;
            actionEnteredTcs.TrySetResult();
            await releaseActionTcs.Task.WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
            return Result.Success("Done");
        }, CancellationToken.None);

        await actionEnteredTcs.Task;
        Assert.That(runningHandle, Is.Not.Null);

        // Act: Dispose pool while action is in-flight with positive UsageCount
        _pool.Dispose();

        // Assert 1: Even after advancing TimeProvider by 600ms (exceeding 500ms timeout), active wrapper/job must NOT be closed or disposed
        _timeProvider.Advance(TimeSpan.FromMilliseconds(600));
        Assert.Multiple(() =>
        {
            Assert.That(runningHandle!.DisposeCount, Is.EqualTo(0),
                "Process wrapper must NOT be disposed while UsageCount remains positive (Finding 1).");
            Assert.That(_jobObjectService.CloseHandleCallCount, Is.EqualTo(0),
                "Job handle must NOT be closed while UsageCount remains positive.");
        });

        // Act 2: Release action to let usage drain to zero
        releaseActionTcs.TrySetResult();
        var result = await executeTask;

        // Assert 2: Once usage drains to zero, synchronous cleanup inside ReleaseUsage closes handles before executeTask returns
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(runningHandle!.DisposeCount, Is.EqualTo(1),
                "Process wrapper must be disposed once synchronously after active usage has drained.");
            Assert.That(_jobObjectService.CloseHandleCallCount, Is.EqualTo(1),
                "Job handle must be closed once synchronously after active usage has drained.");
            Assert.That(_pool.ActiveSlotCount, Is.EqualTo(0),
                "Active slot count must decrement to 0 after disposed execution completes.");
        });
    }

    #endregion

    #region Assign-Before-Decode Gate Safety (Zero Uncontained Send)

    /// <summary>
    /// Safety Invariant: If AssignProcessToJobObject fails, supervisor must immediately kill worker,
    /// quarantine/release slot, and abort with failure without sending image data (no uncontained fallback).
    /// Regression (Review 23 Finding 2): Process access and Kill on failed assignment branch
    /// occurs under active UsageCount protection.
    /// </summary>
    [Test]
    public async Task ExecuteAsync_WhenJobObjectAssignmentFails_ShouldKillWorkerAndFailClosedWithoutSendingData()
    {
        // Arrange
        _jobObjectService.ShouldFailAssign = true;
        var actionExecuted = false;

        // Act
        var result = await _pool.ExecuteAsync<string>((handle, stream, ct) =>
        {
            actionExecuted = true;
            return Task.FromResult(Result.Success("ShouldNotRun"));
        }, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True, "Job Object assignment failure must fail closed.");
            Assert.That(actionExecuted, Is.False, "Worker action must NOT be executed if Job Object assignment failed.");
            Assert.That(_processLauncher.SpawnedProcesses.Count, Is.EqualTo(1));
            Assert.That(_processLauncher.SpawnedProcesses[0].KillCalled, Is.True,
                "Worker must be killed immediately when Job Object assignment fails.");
            Assert.That(InternalStaticUnconfirmedTracker.MonitoringLoopTask, Is.Not.Null,
                "Monitoring loop task must be initialized.");
        });
    }

    #endregion
}
