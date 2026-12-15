using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Services;

/// <summary>
/// Supervisor managing a bounded pool of out-of-process decoder worker micro-processes.
/// Enforces concurrency ceiling (5 slots), bounded queue (10 waiters), end-to-end 2.0s watchdog deadline,
/// single-request terminate-wait-reap protocol, and exit-unconfirmed slot quarantine safety (ERR-32, NFR-01, NFR-02).
/// </summary>
public sealed partial class DecoderWorkerPool : IDisposable
{
    private readonly IProcessLauncher _processLauncher;
    private readonly IJobObjectService _jobObjectService;
    private readonly TimeProvider _timeProvider;
    private readonly DecoderWorkerOptions _options;
    private readonly ILogger<DecoderWorkerPool> _logger;

    private readonly SemaphoreSlim _semaphore;
    private readonly CancellationTokenSource _shutdownCts = new();
    private readonly List<LaunchLease> _inFlightLeases = [];
    private readonly HashSet<ExecutionSlot> _activeSlots = [];
    private readonly object _stateLock = new();

    private int _waitingQueueCount;
    private int _activeSlotCount;
    private int _quarantineCount;
    private bool _disposed;

    internal Func<CancellationToken, Task>? BeforeActionStartHook { get; set; }

    private sealed class ExecutionSlot
    {
        public IProcessHandle? ProcessHandle;
        public IntPtr JobHandle;
        public LaunchLease? Lease;

        // Atomic Usage Ownership & Deferred Cleanup State Machine:
        public int UsageCount;
        public bool CleanupClaimed;
        public bool DeferredCleanupRequired;
        public bool HandlesExtracted;
        public bool ActiveSlotReleased;
    }

    public DecoderWorkerPool(
        IProcessLauncher processLauncher,
        IJobObjectService jobObjectService,
        TimeProvider timeProvider,
        IOptions<DecoderWorkerOptions> options,
        ILogger<DecoderWorkerPool> logger)
    {
        _processLauncher = processLauncher;
        _jobObjectService = jobObjectService;
        _timeProvider = timeProvider;
        _options = options.Value;
        _logger = logger;

        _semaphore = new SemaphoreSlim(_options.MaxConcurrentWorkers, _options.MaxConcurrentWorkers);
    }

    /// <summary>
    /// Number of worker slots currently leased and actively executing or reaping.
    /// </summary>
    public int ActiveSlotCount => Volatile.Read(ref _activeSlotCount);

    /// <summary>
    /// Number of permits currently available in the concurrency semaphore.
    /// </summary>
    public int AvailablePermitCount
    {
        get
        {
            lock (_stateLock)
            {
                if (_disposed)
                {
                    return 0;
                }
                return _semaphore.CurrentCount;
            }
        }
    }

    /// <summary>
    /// Number of worker slots permanently quarantined due to unconfirmed process exit or cleanup failures (ERR-32).
    /// </summary>
    public int QuarantineCount => Volatile.Read(ref _quarantineCount);

    /// <summary>
    /// Executes an isolated action with a freshly spawned, Job-Object-contained worker process.
    /// </summary>
    public Task<Result<TResult>> ExecuteAsync<TResult>(
        Func<IProcessHandle, Stream, CancellationToken, Task<Result<TResult>>> action,
        CancellationToken callerCt = default)
    {
        return ExecuteAsync(action, Stream.Null, callerCt);
    }

    /// <summary>
    /// Executes an isolated action with a freshly spawned, Job-Object-contained worker process.
    /// </summary>
    public async Task<Result<TResult>> ExecuteAsync<TResult>(
        Func<IProcessHandle, Stream, CancellationToken, Task<Result<TResult>>> action,
        Stream inputStream,
        CancellationToken callerCt = default)
    {
        CancellationToken shutdownToken;
        lock (_stateLock)
        {
            if (_disposed)
            {
                return Result.Failure<TResult>(StorageErrors.DecoderBusy);
            }

            // Step 1: Bounded Queue Admission Check synchronized with shutdown
            if (_waitingQueueCount >= _options.MaxQueueLength)
            {
                _logger.LogWarning("Decoder worker queue capacity exceeded ({QueueCount} >= {MaxQueue}). Rejecting request with Storage.DecoderBusy.",
                    _waitingQueueCount, _options.MaxQueueLength);
                return Result.Failure<TResult>(StorageErrors.DecoderBusy);
            }

            _waitingQueueCount++;
            shutdownToken = _shutdownCts.Token;
        }

        // Step 2: Acquire Concurrency Permit with QueueTimeout & Shutdown awareness
        try
        {
            using var queueTimeoutCts = new CancellationTokenSource();
            using var queueTimer = _timeProvider.CreateTimer(
                static state =>
                {
                    try
                    {
                        ((CancellationTokenSource)state!).Cancel();
                    }
                    catch (ObjectDisposedException)
                    {
                    }
                },
                queueTimeoutCts,
                _options.QueueTimeout,
                Timeout.InfiniteTimeSpan);

            try
            {
                using var queueLinkedCts = CancellationTokenSource.CreateLinkedTokenSource(
                    callerCt,
                    queueTimeoutCts.Token,
                    shutdownToken);

                await _semaphore.WaitAsync(queueLinkedCts.Token);
            }
            catch (OperationCanceledException) when (callerCt.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException) when (shutdownToken.IsCancellationRequested)
            {
                return Result.Failure<TResult>(StorageErrors.DecoderBusy);
            }
            catch (OperationCanceledException) when (queueTimeoutCts.IsCancellationRequested)
            {
                _logger.LogWarning("Decoder worker queue wait expired ({QueueTimeout}s). Returning Storage.DecoderBusy.",
                    _options.QueueTimeout.TotalSeconds);
                return Result.Failure<TResult>(StorageErrors.DecoderBusy);
            }
            catch (ObjectDisposedException)
            {
                callerCt.ThrowIfCancellationRequested();
                return Result.Failure<TResult>(StorageErrors.DecoderBusy);
            }
        }
        finally
        {
            lock (_stateLock)
            {
                _waitingQueueCount--;
            }
        }

        // Step 3: Slot Leased - Track Active Slot atomically with shutdown check
        var slot = new ExecutionSlot();
        var lease = new LaunchLease();
        slot.Lease = lease;

        lock (_stateLock)
        {
            if (_disposed)
            {
                return Result.Failure<TResult>(StorageErrors.DecoderBusy);
            }
            Interlocked.Increment(ref _activeSlotCount);
            _activeSlots.Add(slot);
            _inFlightLeases.Add(lease);
        }

        // Step 4: End-to-End Hard 2.0s Deadline Watchdog & Containment
        var forceKillRequired = true;
        var callerCancelled = false;
        var result = Result.Failure<TResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
        Task<Result<TResult>>? executionTask = null;
        CancellationTokenSource? hardWatchdogCts = null;
        ITimer? hardWatchdogTimer = null;
        CancellationTokenRegistration callerRegistration = default;
        CancellationTokenSource? slotLinkedCts = null;
        var watchdogCallbackEntered = 0;
        var watchdogCallbackDoneTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        try
        {
            var pipeName = $"hqscare-pipe-{Guid.NewGuid():N}";
            var arguments = string.IsNullOrWhiteSpace(_options.ArgumentsPrefix)
                ? pipeName
                : $"{_options.ArgumentsPrefix} {pipeName}";

            var watchdogCts = new CancellationTokenSource();
            hardWatchdogCts = watchdogCts;
            var watchdogTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

            void KillProcessIfAny()
            {
                IProcessHandle? procToKill = null;
                lock (_stateLock)
                {
                    if (!slot.CleanupClaimed && slot.ProcessHandle != null)
                    {
                        procToKill = slot.ProcessHandle;
                        slot.UsageCount++;
                    }
                }

                if (procToKill != null)
                {
                    try
                    {
                        if (!procToKill.HasExited)
                        {
                            procToKill.Kill(entireProcessTree: true);
                        }
                    }
                    catch
                    {
                    }
                    finally
                    {
                        ReleaseUsage(slot);
                    }
                }
            }

            hardWatchdogTimer = _timeProvider.CreateTimer(
                _ =>
                {
                    Interlocked.Exchange(ref watchdogCallbackEntered, 1);
                    try
                    {
                        try { watchdogCts.Cancel(); } catch { }
                        KillProcessIfAny();
                        watchdogTcs.TrySetResult(true);
                    }
                    finally
                    {
                        watchdogCallbackDoneTcs.TrySetResult();
                    }
                },
                null,
                _options.HardTimeout,
                Timeout.InfiniteTimeSpan);

            var callerCancelTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            CancellationToken slotToken;
            try
            {
                callerRegistration = callerCt.Register(() =>
                {
                    try { watchdogCts.Cancel(); } catch { }
                    KillProcessIfAny();
                    callerCancelTcs.TrySetResult(true);
                });

                slotLinkedCts = CancellationTokenSource.CreateLinkedTokenSource(
                    callerCt,
                    watchdogCts.Token,
                    shutdownToken);
                slotToken = slotLinkedCts.Token;
            }
            catch (ObjectDisposedException)
            {
                callerCt.ThrowIfCancellationRequested();
                return Result.Failure<TResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
            }

            var workerTask = Task.Run(async () =>
            {
                lock (_stateLock)
                {
                    if (_disposed || slot.CleanupClaimed || lease.State != LaunchLeaseState.Active || watchdogTcs.Task.IsCompleted || callerCancelTcs.Task.IsCompleted)
                    {
                        return Result.Failure<TResult>(watchdogTcs.Task.IsCompleted
                            ? CareTaskErrors.PhotoAttachment.DecodeTimeout
                            : CareTaskErrors.PhotoAttachment.DecodeFailed);
                    }
                }

                // Step A: Create dedicated per-worker Job Object
                IntPtr job = IntPtr.Zero;
                try
                {
                    job = _jobObjectService.CreateJobObject($"HQSCare_Worker_{Guid.NewGuid():N}");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to create dedicated Job Object for worker.");
                }

                if (job == IntPtr.Zero)
                {
                    _logger.LogError("Containment fail-closed: Job Object handle is null or unsupported platform.");
                    return Result.Failure<TResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
                }

                bool abortJob = false;
                lock (_stateLock)
                {
                    if (_disposed || slot.CleanupClaimed || slotToken.IsCancellationRequested || lease.State != LaunchLeaseState.Active)
                    {
                        abortJob = true;
                    }
                    else
                    {
                        slot.JobHandle = job;
                    }
                }

                if (abortJob)
                {
                    bool closed = false;
                    try { closed = _jobObjectService.CloseHandle(job); } catch { }
                    if (!closed)
                    {
                        InternalStaticUnconfirmedTracker.TrackJobTombstone(job);
                    }
                    return Result.Failure<TResult>(watchdogTcs.Task.IsCompleted
                        ? CareTaskErrors.PhotoAttachment.DecodeTimeout
                        : CareTaskErrors.PhotoAttachment.DecodeFailed);
                }

                // Step B: Start worker process
                IProcessHandle? proc = null;
                var resolvedExecutablePath = _options.GetResolvedExecutablePath();
                var launchExecutablePath = resolvedExecutablePath;
                var launchArguments = arguments;
                if (!OperatingSystem.IsWindows() &&
                    resolvedExecutablePath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                {
                    launchExecutablePath = "dotnet";
                    launchArguments = string.IsNullOrWhiteSpace(arguments)
                        ? $"\"{resolvedExecutablePath}\""
                        : $"\"{resolvedExecutablePath}\" {arguments}";
                }

                try
                {
                    proc = _processLauncher.Start(launchExecutablePath, launchArguments);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to start decoder worker process at '{Path}'.", resolvedExecutablePath);
                    return Result.Failure<TResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
                }

                bool lateArrival = false;
                lock (_stateLock)
                {
                    _inFlightLeases.Remove(lease);
                    if (_disposed || slot.CleanupClaimed || slotToken.IsCancellationRequested || lease.State != LaunchLeaseState.Active)
                    {
                        lateArrival = true;
                    }
                    else
                    {
                        slot.ProcessHandle = proc;
                    }
                }

                if (lateArrival)
                {
                    await CleanUpProcessOutsideLockAsync(proc);
                    return Result.Failure<TResult>(watchdogTcs.Task.IsCompleted
                        ? CareTaskErrors.PhotoAttachment.DecodeTimeout
                        : CareTaskErrors.PhotoAttachment.DecodeFailed);
                }

                // Step C: Assign to Job Object before any data is sent with single-owner usage protection
                IntPtr assignJob;
                IProcessHandle assignProc;
                lock (_stateLock)
                {
                    if (_disposed || slot.CleanupClaimed || slotToken.IsCancellationRequested || slot.JobHandle == IntPtr.Zero || slot.ProcessHandle == null)
                    {
                        return Result.Failure<TResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
                    }
                    assignJob = slot.JobHandle;
                    assignProc = slot.ProcessHandle;
                    slot.UsageCount++;
                }

                var assigned = false;
                try
                {
                    try
                    {
                        assigned = _jobObjectService.AssignProcessToJobObject(assignJob, assignProc.Handle);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Exception assigning worker process {ProcessId} to Job Object.", assignProc.Id);
                    }

                    if (!assigned)
                    {
                        _logger.LogError("Failed to assign worker process {ProcessId} to Job Object. Enforcing fail-closed containment.", assignProc.Id);
                        try { assignProc.Kill(entireProcessTree: true); } catch { }
                        return Result.Failure<TResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
                    }
                }
                finally
                {
                    ReleaseUsage(slot);
                }

                // Test seam right before action admission
                if (BeforeActionStartHook is { } hook)
                {
                    await hook(slotToken);
                }

                // Step D: Invoke action callback under strict atomic admission
                lock (_stateLock)
                {
                    if (_disposed || slot.CleanupClaimed || slotToken.IsCancellationRequested)
                    {
                        return Result.Failure<TResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
                    }
                    slot.UsageCount++;
                }

                try
                {
                    var actTask = action(assignProc, inputStream, slotToken);
                    return await actTask;
                }
                catch (OperationCanceledException) when (callerCt.IsCancellationRequested || watchdogCts.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Decoder worker action invocation threw exception for process {ProcessId}.", assignProc.Id);
                    try { assignProc.Kill(entireProcessTree: true); } catch { }
                    return Result.Failure<TResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
                }
                finally
                {
                    ReleaseUsage(slot);
                }
            });
            executionTask = workerTask;

            var completedTask = await Task.WhenAny(workerTask, watchdogTcs.Task, callerCancelTcs.Task);

            if (completedTask == callerCancelTcs.Task)
            {
                callerCancelled = true;
                KillProcessIfAny();
            }
            else if (completedTask == watchdogTcs.Task)
            {
                KillProcessIfAny();
                result = Result.Failure<TResult>(CareTaskErrors.PhotoAttachment.DecodeTimeout);
            }
            else
            {
                // executionTask completed
                try
                {
                    result = await workerTask;
                    if (result.IsSuccess)
                    {
                        forceKillRequired = false; // Normal single-request worker will exit on its own
                    }
                    else
                    {
                        forceKillRequired = true;
                        KillProcessIfAny();
                        if (watchdogCts.IsCancellationRequested && !callerCt.IsCancellationRequested)
                        {
                            result = Result.Failure<TResult>(CareTaskErrors.PhotoAttachment.DecodeTimeout);
                        }
                    }
                }
                catch (OperationCanceledException) when (callerCt.IsCancellationRequested)
                {
                    callerCancelled = true;
                    forceKillRequired = true;
                    KillProcessIfAny();
                }
                catch (OperationCanceledException) when (watchdogCts.IsCancellationRequested)
                {
                    forceKillRequired = true;
                    KillProcessIfAny();
                    result = Result.Failure<TResult>(CareTaskErrors.PhotoAttachment.DecodeTimeout);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Decoder worker execution task threw unexpected exception.");
                    forceKillRequired = true;
                    KillProcessIfAny();
                    result = Result.Failure<TResult>(CareTaskErrors.PhotoAttachment.DecodeFailed);
                }
            }

            // Atomic reader-stop coordination: close action admission permanently under lock
            lock (_stateLock)
            {
                slot.CleanupClaimed = true;
            }
        }
        finally
        {
            await callerRegistration.DisposeAsync();
            if (hardWatchdogTimer != null)
            {
                await hardWatchdogTimer.DisposeAsync();
            }
            if (Volatile.Read(ref watchdogCallbackEntered) == 1)
            {
                await watchdogCallbackDoneTcs.Task;
            }

            if (executionTask is { IsCompleted: false })
            {
                var drainBudget = _options.ExitReaperTimeout > TimeSpan.Zero && _options.ExitReaperTimeout < TimeSpan.FromMilliseconds(250)
                    ? _options.ExitReaperTimeout
                    : TimeSpan.FromMilliseconds(250);
                try
                {
                    await executionTask.WaitAsync(drainBudget, CancellationToken.None);
                }
                catch
                {
                    // Cooperative cancellation faulted/canceled or uncooperative action timed out; checked via IsCompleted below.
                }
            }

            var actionConfirmedStopped = executionTask?.IsCompleted ?? true;

            // Step 5: Terminate-Wait-Reap Protocol & Quarantine Safety
            await ReapWorkerAndReleasePermitAsync(slot, forceKillRequired, actionConfirmedStopped);

            slotLinkedCts?.Dispose();
            hardWatchdogCts?.Dispose();
        }

        if (callerCancelled)
        {
            callerCt.ThrowIfCancellationRequested();
        }

        return result;
    }

    public void Dispose()
    {
        List<ExecutionSlot> slotsToDrain = [];

        lock (_stateLock)
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;

            // Mark all in-flight launch leases as aborted by shutdown
            foreach (var lease in _inFlightLeases)
            {
                lease.State = LaunchLeaseState.AbortedByShutdown;
            }
            _inFlightLeases.Clear();

            // Collect active slots to coordinate safe shutdown
            foreach (var slot in _activeSlots)
            {
                if (!slot.CleanupClaimed)
                {
                    slot.CleanupClaimed = true;
                    slotsToDrain.Add(slot);
                }
            }
        }

        // External cancellation outside _stateLock signals all in-flight operations to abort
        try
        {
            _shutdownCts.Cancel();
        }
        catch
        {
        }

        // Clean up unclaimed slots without waiting arbitrarily:
        // if UsageCount > 0, defer handle extraction and cleanup to ReleaseUsage when UsageCount hits 0.
        foreach (var slot in slotsToDrain)
        {
            IProcessHandle? proc = null;
            IntPtr job = IntPtr.Zero;

            lock (_stateLock)
            {
                if (!slot.HandlesExtracted)
                {
                    if (slot.UsageCount == 0)
                    {
                        slot.HandlesExtracted = true;
                        proc = slot.ProcessHandle;
                        slot.ProcessHandle = null;
                        job = slot.JobHandle;
                        slot.JobHandle = IntPtr.Zero;
                        _activeSlots.Remove(slot);
                    }
                    else
                    {
                        slot.DeferredCleanupRequired = true;
                    }
                }
            }

            CloseExtractedHandlesOutsideLock(proc, job);
        }

        try { _shutdownCts.Dispose(); } catch { }
        try { _semaphore.Dispose(); } catch { }
    }
}
