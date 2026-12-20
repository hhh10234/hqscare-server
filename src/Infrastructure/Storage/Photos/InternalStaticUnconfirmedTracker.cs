using System.Collections.Concurrent;

namespace HQSCare.Infrastructure.Services;

/// <summary>
/// Independent static coordinator managing unconfirmed process and Job Object liabilities
/// across the lifetime of the process/AppDomain, adhering to the single-owner rule.
/// </summary>
internal static class InternalStaticUnconfirmedTracker
{
    private static readonly object _trackerLock = new();
    private static readonly HashSet<IProcessHandle> _unconfirmedProcesses = [];
    private static readonly HashSet<IProcessHandle> _inProcess = [];
    private static readonly ConcurrentBag<IntPtr> _unclosedJobTombstones = [];
    private static readonly ConcurrentBag<IProcessHandle> _faultedWrappers = [];
    private static int _monitoringLoopStarted;
    internal static Task? MonitoringLoopTask { get; private set; }
    internal static Action<IProcessHandle>? BeforeFaultedWrapperAddHook { get; set; }

    public static int UnconfirmedProcessesCount
    {
        get
        {
            lock (_trackerLock)
            {
                return _unconfirmedProcesses.Count;
            }
        }
    }

    public static int UnclosedJobTombstonesCount => _unclosedJobTombstones.Count;
    public static int FaultedWrappersCount => _faultedWrappers.Count;

    public static void TrackProcess(IProcessHandle processHandle)
    {
        if (processHandle == null)
        {
            return;
        }

        lock (_trackerLock)
        {
            _unconfirmedProcesses.Add(processHandle);
        }
        EnsureMonitoringLoopStarted();
    }

    public static bool IsProcessTracked(IProcessHandle processHandle)
    {
        if (processHandle == null)
        {
            return false;
        }

        lock (_trackerLock)
        {
            return _unconfirmedProcesses.Contains(processHandle);
        }
    }

    public static void TrackJobTombstone(IntPtr jobHandle)
    {
        if (jobHandle == IntPtr.Zero)
        {
            return;
        }
        _unclosedJobTombstones.Add(jobHandle);
    }

    public static void TrackFaultedWrapper(IProcessHandle processHandle)
    {
        if (processHandle == null)
        {
            return;
        }
        _faultedWrappers.Add(processHandle);
    }

    public static void TriggerMonitoringPass()
    {
        // Seam for unit test observation to trigger a single consumer iteration synchronously
        PerformMonitoringPass();
    }

    private static void EnsureMonitoringLoopStarted()
    {
        if (Interlocked.CompareExchange(ref _monitoringLoopStarted, 1, 0) == 0)
        {
            try
            {
                MonitoringLoopTask = Task.Run(ProcessMonitoringLoopAsync);
            }
            catch
            {
                // Scheduling failure does NOT undo ownership transfer:
                // record remains rooted in _unconfirmedProcesses; liability retained by Tracker.
            }
        }
    }

    private static async Task ProcessMonitoringLoopAsync()
    {
        while (true)
        {
            try
            {
                await Task.Delay(1000).ConfigureAwait(false);
                PerformMonitoringPass();
            }
            catch
            {
                // Background delay failure - items remain rooted in _unconfirmedProcesses
            }
        }
    }

    private static void PerformMonitoringPass()
    {
        List<IProcessHandle> snapshot;
        lock (_trackerLock)
        {
            if (_unconfirmedProcesses.Count == 0)
            {
                return;
            }

            snapshot = [];
            try
            {
                foreach (var proc in _unconfirmedProcesses)
                {
                    if (_inProcess.Add(proc))
                    {
                        snapshot.Add(proc);
                    }
                }
            }
            catch
            {
                // Allocation failure during snapshot building: do not leave added items stuck in _inProcess
                foreach (var proc in snapshot)
                {
                    _inProcess.Remove(proc);
                }
                throw;
            }

            if (snapshot.Count == 0)
            {
                return;
            }
        }

        foreach (var proc in snapshot)
        {
            var exited = false;
            try
            {
                exited = proc.HasExited;
            }
            catch
            {
                exited = false;
            }

            if (!exited)
            {
                try
                {
                    proc.Kill(entireProcessTree: true);
                }
                catch
                {
                }

                lock (_trackerLock)
                {
                    _inProcess.Remove(proc);
                }
                // Process remains rooted in _unconfirmedProcesses! NEVER dequeued or dropped!
            }
            else
            {
                // Process has confirmed exited: attempt disposal or transfer to _faultedWrappers
                var rootTransferredOrDisposed = false;
                try
                {
                    try
                    {
                        proc.Dispose();
                        rootTransferredOrDisposed = true;
                    }
                    catch
                    {
                        // Dispose threw: transfer liability to _faultedWrappers
                        BeforeFaultedWrapperAddHook?.Invoke(proc);
                        _faultedWrappers.Add(proc);
                        rootTransferredOrDisposed = true;
                    }
                }
                finally
                {
                    lock (_trackerLock)
                    {
                        _inProcess.Remove(proc);
                        if (rootTransferredOrDisposed)
                        {
                            _unconfirmedProcesses.Remove(proc);
                        }
                    }
                }
            }
        }
    }
}
