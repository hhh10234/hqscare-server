using Microsoft.Extensions.Logging;

namespace HQSCare.Infrastructure.Services;

public sealed partial class DecoderWorkerPool
{
    private void ReleaseUsage(ExecutionSlot slot)
    {
        IProcessHandle? procToCleanup = null;
        IntPtr jobToClose = IntPtr.Zero;

        lock (_stateLock)
        {
            slot.UsageCount--;
            if (slot.UsageCount == 0 && slot.DeferredCleanupRequired && !slot.HandlesExtracted)
            {
                slot.HandlesExtracted = true;
                procToCleanup = slot.ProcessHandle;
                slot.ProcessHandle = null;
                jobToClose = slot.JobHandle;
                slot.JobHandle = IntPtr.Zero;
                _activeSlots.Remove(slot);
                if (slot.Lease != null)
                {
                    _inFlightLeases.Remove(slot.Lease);
                }
            }
        }

        CloseExtractedHandlesOutsideLock(procToCleanup, jobToClose);
    }

    private void CloseExtractedHandlesOutsideLock(IProcessHandle? proc, IntPtr job)
    {
        if (job != IntPtr.Zero)
        {
            bool closed = false;
            try
            {
                closed = _jobObjectService.CloseHandle(job);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Exception closing native Job Object handle.");
            }

            if (!closed)
            {
                InternalStaticUnconfirmedTracker.TrackJobTombstone(job);
            }
        }

        if (proc != null)
        {
            CleanUpProcessOutsideLock(proc);
        }
    }

    private static void TryKillProcess(IProcessHandle proc)
    {
        try
        {
            var alreadyExited = false;
            try { alreadyExited = proc.HasExited; } catch { }
            if (!alreadyExited)
            {
                proc.Kill(entireProcessTree: true);
            }
        }
        catch
        {
        }
    }

    private static void DisposeOrTrackProcess(IProcessHandle proc)
    {
        var hasExited = false;
        try
        {
            hasExited = proc.HasExited;
        }
        catch
        {
            hasExited = false;
        }

        if (hasExited)
        {
            try
            {
                proc.Dispose();
            }
            catch
            {
                InternalStaticUnconfirmedTracker.TrackFaultedWrapper(proc);
            }
        }
        else
        {
            InternalStaticUnconfirmedTracker.TrackProcess(proc);
        }
    }

    private static void CleanUpProcessOutsideLock(IProcessHandle proc)
    {
        TryKillProcess(proc);
        DisposeOrTrackProcess(proc);
    }

    private async Task CleanUpProcessOutsideLockAsync(IProcessHandle proc)
    {
        TryKillProcess(proc);

        using (var cts = new CancellationTokenSource())
        using (var timer = _timeProvider.CreateTimer(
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
            cts,
            _options.ExitReaperTimeout,
            Timeout.InfiniteTimeSpan))
        {
            try
            {
                await proc.WaitForExitAsync(cts.Token);
            }
            catch
            {
            }
        }

        DisposeOrTrackProcess(proc);
    }

    private async Task ReapWorkerAndReleasePermitAsync(
        ExecutionSlot slot,
        bool forceKill,
        bool actionConfirmedStopped)
    {
        bool deferred = false;
        bool handlesExtractedByReaper = false;
        IProcessHandle? procToReap = null;
        IntPtr jobToClose = IntPtr.Zero;
        bool isPendingSlot = false;
        bool logDeferredQuarantine = false;
        bool logAlreadyExtractedQuarantine = false;

        lock (_stateLock)
        {
            slot.CleanupClaimed = true;

            if (!slot.HandlesExtracted)
            {
                if (slot.UsageCount > 0)
                {
                    slot.DeferredCleanupRequired = true;
                    deferred = true;

                    if (!slot.ActiveSlotReleased)
                    {
                        slot.ActiveSlotReleased = true;
                        Interlocked.Decrement(ref _activeSlotCount);
                    }

                    if (!_disposed)
                    {
                        Interlocked.Increment(ref _quarantineCount);
                        logDeferredQuarantine = true;
                    }
                }
                else
                {
                    slot.HandlesExtracted = true;
                    handlesExtractedByReaper = true;

                    procToReap = slot.ProcessHandle;
                    slot.ProcessHandle = null;

                    jobToClose = slot.JobHandle;
                    slot.JobHandle = IntPtr.Zero;

                    _activeSlots.Remove(slot);

                    if (slot.Lease != null)
                    {
                        _inFlightLeases.Remove(slot.Lease);
                        if (procToReap == null)
                        {
                            slot.Lease.State = LaunchLeaseState.AbortedByTimeout;
                        }
                    }

                    if (procToReap == null)
                    {
                        isPendingSlot = true;
                    }
                }
            }
            else
            {
                if (!slot.ActiveSlotReleased)
                {
                    slot.ActiveSlotReleased = true;
                    Interlocked.Decrement(ref _activeSlotCount);
                }

                if (!_disposed)
                {
                    Interlocked.Increment(ref _quarantineCount);
                    logAlreadyExtractedQuarantine = true;
                }
            }
        }

        if (deferred)
        {
            if (logDeferredQuarantine && _logger.IsEnabled(LogLevel.Critical))
            {
                _logger.LogCritical(
                    "Worker execution did not drain active usage (UsageCount > 0). Quarantined (ERR-32); permit withheld and physical cleanup deferred.");
            }
            return;
        }

        if (!handlesExtractedByReaper)
        {
            if (logAlreadyExtractedQuarantine && _logger.IsEnabled(LogLevel.Critical))
            {
                _logger.LogCritical(
                    "Worker slot handles already extracted prior to reap. Quarantined (ERR-32); permit withheld.");
            }
            return;
        }

        // Step 2: 100% Cleanup outside _stateLock
        bool jobClosedSuccess = true;
        if (jobToClose != IntPtr.Zero)
        {
            try
            {
                jobClosedSuccess = _jobObjectService.CloseHandle(jobToClose);
            }
            catch (Exception ex)
            {
                jobClosedSuccess = false;
                _logger.LogWarning(ex, "Exception closing native Job Object handle.");
            }

            if (!jobClosedSuccess)
            {
                InternalStaticUnconfirmedTracker.TrackJobTombstone(jobToClose);
                jobToClose = IntPtr.Zero; // donor relinquishes local ownership
            }
        }

        if (isPendingSlot || procToReap == null)
        {
            // Pending startup: Gate is actionConfirmedStopped && jobClosedSuccess && !_disposed
            var logPendingQuarantine = false;
            lock (_stateLock)
            {
                if (!slot.ActiveSlotReleased)
                {
                    slot.ActiveSlotReleased = true;
                    Interlocked.Decrement(ref _activeSlotCount);
                }

                if (_disposed)
                {
                    return;
                }

                if (actionConfirmedStopped && jobClosedSuccess)
                {
                    _semaphore.Release();
                }
                else
                {
                    Interlocked.Increment(ref _quarantineCount);
                    logPendingQuarantine = true;
                }
            }

            if (logPendingQuarantine && _logger.IsEnabled(LogLevel.Critical))
            {
                _logger.LogCritical("Pending slot failed cleanup or timed out before process started. Quarantined (ERR-32); permit withheld.");
            }
            return;
        }

        // Active slot cleanup outside lock
        var killSucceeded = true;
        if (forceKill)
        {
            try
            {
                if (!procToReap.HasExited)
                {
                    procToReap.Kill(entireProcessTree: true);
                }
            }
            catch (Exception ex)
            {
                killSucceeded = false;
                _logger.LogWarning(ex, "Exception while force-killing worker process {ProcessId}.", procToReap.Id);
            }
        }

        // Wait up to ExitReaperTimeout (500ms) for confirmed process exit
        using (var reaperCts = new CancellationTokenSource())
        using (var reaperTimer = _timeProvider.CreateTimer(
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
            reaperCts,
            _options.ExitReaperTimeout,
            Timeout.InfiniteTimeSpan))
        {
            try
            {
                await procToReap.WaitForExitAsync(reaperCts.Token);
            }
            catch
            {
            }
        }

        var hasExited = false;
        try
        {
            hasExited = procToReap.HasExited;
        }
        catch (Exception ex)
        {
            hasExited = false;
            _logger.LogWarning(ex, "Failed to query HasExited for process {ProcessId}.", procToReap.Id);
        }

        var procDisposedSuccess = false;
        if (hasExited)
        {
            try
            {
                procToReap.Dispose();
                procDisposedSuccess = true;
            }
            catch (Exception ex)
            {
                procDisposedSuccess = false;
                _logger.LogWarning(ex, "Exception while disposing worker process wrapper {ProcessId}.", procToReap.Id);
                InternalStaticUnconfirmedTracker.TrackFaultedWrapper(procToReap);
                procToReap = null;
            }
        }
        else
        {
            InternalStaticUnconfirmedTracker.TrackProcess(procToReap);
            procToReap = null;
        }

        // Step 3: Quadruple-gate evaluation under _stateLock
        var logActiveQuarantine = false;
        var failedProcessId = 0;
        var handlesClosed = jobClosedSuccess && procDisposedSuccess;

        lock (_stateLock)
        {
            if (!slot.ActiveSlotReleased)
            {
                slot.ActiveSlotReleased = true;
                Interlocked.Decrement(ref _activeSlotCount);
            }

            if (_disposed)
            {
                return;
            }

            var canReleasePermit = killSucceeded && hasExited && actionConfirmedStopped && handlesClosed;

            if (canReleasePermit)
            {
                _semaphore.Release();
            }
            else
            {
                Interlocked.Increment(ref _quarantineCount);
                logActiveQuarantine = true;
                failedProcessId = procToReap?.Id ?? 0;
            }
        }

        if (logActiveQuarantine && _logger.IsEnabled(LogLevel.Critical))
        {
            _logger.LogCritical(
                "Worker process {ProcessId} exit/cleanup unconfirmed (kill={KillOk}, exited={Exited}, stopped={Stopped}, closed={Closed}). Quarantined (ERR-32); permit withheld.",
                failedProcessId, killSucceeded, hasExited, actionConfirmedStopped, handlesClosed);
        }
    }
}
