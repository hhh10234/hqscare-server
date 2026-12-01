using HQSCare.Infrastructure.Services;

namespace HQSCare.Infrastructure.UnitTests.Harness;

/// <summary>
/// Controllable in-memory test double for <see cref="IProcessLauncher"/> and <see cref="IProcessHandle"/>
/// allowing deterministic simulation of process startup, hanging, crash, exit delays, and quarantine
/// without spawning physical operating system processes.
/// </summary>
internal sealed class MockProcessLauncher : IProcessLauncher
{
    private readonly object _lock = new();
    private readonly List<MockProcessHandle> _spawnedProcesses = [];
    private int _nextPid = 1000;

    public IReadOnlyList<MockProcessHandle> SpawnedProcesses
    {
        get
        {
            lock (_lock)
            {
                return [.. _spawnedProcesses];
            }
        }
    }

    public Func<string, string, MockProcessHandle>? CustomSpawner { get; set; }

    public TimeSpan StartupDelay { get; set; } = TimeSpan.Zero;

    public bool ShouldFailStartup { get; set; }

    public TaskCompletionSource StartEnteredTcs { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ManualResetEventSlim? StartBarrier { get; set; }

    public TaskCompletionSource<MockProcessHandle> ProcessSpawnedTcs { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public IProcessHandle Start(string executablePath, string arguments)
    {
        StartEnteredTcs.TrySetResult();

        StartBarrier?.Wait();

        if (ShouldFailStartup)
        {
            throw new InvalidOperationException($"Simulated process startup failure for '{executablePath}'.");
        }

        if (CustomSpawner != null)
        {
            var customProcess = CustomSpawner(executablePath, arguments);
            lock (_lock)
            {
                _spawnedProcesses.Add(customProcess);
            }
            ProcessSpawnedTcs.TrySetResult(customProcess);
            return customProcess;
        }

        var process = new MockProcessHandle(
            id: Interlocked.Increment(ref _nextPid),
            executablePath: executablePath,
            arguments: arguments);

        lock (_lock)
        {
            _spawnedProcesses.Add(process);
        }
        ProcessSpawnedTcs.TrySetResult(process);
        return process;
    }

    public void CompleteProcess(int processId, int exitCode = 0)
    {
        MockProcessHandle? proc;
        lock (_lock)
        {
            proc = _spawnedProcesses.FirstOrDefault(p => p.Id == processId);
        }
        proc?.CompleteExit(exitCode);
    }
}

/// <summary>
/// Controllable in-memory test double for <see cref="IProcessHandle"/>.
/// Cleanly separates production interface contracts from test-only completion mechanisms.
/// </summary>
internal sealed class MockProcessHandle(int id, string executablePath, string arguments) : IProcessHandle
{
    private readonly TaskCompletionSource _exitTcs = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object _exitCallbacksLock = new();
    private readonly List<Action> _exitCallbacks = [];

    public int Id { get; } = id;

    public IntPtr Handle { get; } = new IntPtr(id * 100);

    public string ExecutablePath { get; } = executablePath;

    public string Arguments { get; } = arguments;

    public bool HasExited { get; set; }

    public int ExitCode { get; set; }

    public bool KillCalled { get; private set; }

    public bool KillEntireProcessTree { get; private set; }

    public int DisposeCount { get; private set; }

    public bool SimulateExitHang { get; set; }

    public TaskCompletionSource WaitForExitEnteredTcs { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource DisposeTcs { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public TaskCompletionSource? ExitCompletionBarrier { get; set; }

    public bool AutoCompleteOnWaitForExit { get; set; } = true;

    public Action? OnDisposeAction { get; set; }

    public bool ShouldThrowOnKill { get; set; }

    public void Kill(bool entireProcessTree = true)
    {
        KillCalled = true;
        KillEntireProcessTree = entireProcessTree;

        if (ShouldThrowOnKill)
        {
            throw new InvalidOperationException("Simulated process Kill failure.");
        }

        // If exit is governed by an explicit barrier or exit hang, keep exit unconfirmed
        if (!SimulateExitHang && ExitCompletionBarrier == null)
        {
            List<Action>? callbacks;
            lock (_exitCallbacksLock)
            {
                HasExited = true;
                ExitCode = -1;
                callbacks = DrainExitCallbacksLocked();
            }
            _exitTcs.TrySetResult();
            InvokeCallbacks(callbacks);
        }
    }

    public async Task WaitForExitAsync(CancellationToken ct = default)
    {
        WaitForExitEnteredTcs.TrySetResult();

        if (HasExited)
        {
            return;
        }

        if (SimulateExitHang)
        {
            // Hang indefinitely until cancelled by caller's timeout token
            await Task.Delay(Timeout.Infinite, ct);
            return;
        }

        if (ExitCompletionBarrier != null)
        {
            await ExitCompletionBarrier.Task.WaitAsync(ct);
            HasExited = true;
            ExitCode = KillCalled ? -1 : 0;
            _exitTcs.TrySetResult();
            return;
        }

        if (AutoCompleteOnWaitForExit)
        {
            HasExited = true;
            ExitCode = KillCalled ? -1 : 0;
            _exitTcs.TrySetResult();
            return;
        }

        await _exitTcs.Task.WaitAsync(ct);
    }

    public void CompleteExit(int exitCode = 0)
    {
        List<Action>? callbacks;
        lock (_exitCallbacksLock)
        {
            HasExited = true;
            ExitCode = exitCode;
            callbacks = DrainExitCallbacksLocked();
        }
        _exitTcs.TrySetResult();
        InvokeCallbacks(callbacks);
    }

    public IDisposable RegisterExitCallback(Action callback)
    {
        ArgumentNullException.ThrowIfNull(callback);

        var invokeImmediately = false;
        lock (_exitCallbacksLock)
        {
            if (HasExited)
            {
                invokeImmediately = true;
            }
            else
            {
                _exitCallbacks.Add(callback);
            }
        }

        if (invokeImmediately)
        {
            try
            {
                callback();
            }
            catch
            {
            }
            return NoOpDisposable.Instance;
        }

        return new ExitCallbackRegistration(this, callback);
    }

    private List<Action>? DrainExitCallbacksLocked()
    {
        if (_exitCallbacks.Count == 0)
        {
            return null;
        }

        List<Action> callbacks = [.. _exitCallbacks];
        _exitCallbacks.Clear();
        return callbacks;
    }

    private static void InvokeCallbacks(List<Action>? callbacks)
    {
        if (callbacks == null)
        {
            return;
        }

        foreach (var callback in callbacks)
        {
            try
            {
                callback();
            }
            catch
            {
            }
        }
    }

    private sealed class ExitCallbackRegistration(MockProcessHandle owner, Action callback) : IDisposable
    {
        public void Dispose()
        {
            lock (owner._exitCallbacksLock)
            {
                owner._exitCallbacks.Remove(callback);
            }
        }
    }

    private sealed class NoOpDisposable : IDisposable
    {
        public static readonly NoOpDisposable Instance = new();

        public void Dispose()
        {
        }
    }

    public bool ShouldThrowOnDispose { get; set; }

    public void Dispose()
    {
        DisposeCount++;
        OnDisposeAction?.Invoke();

        if (ShouldThrowOnDispose)
        {
            throw new InvalidOperationException("Simulated process wrapper Dispose failure.");
        }

        DisposeTcs.TrySetResult();
    }
}

/// <summary>
/// Controllable BCL-compliant <see cref="TimeProvider"/> test double implementing virtual time
/// and timer advancement using standard .NET BCL APIs without requiring external NuGet packages.
/// </summary>
internal sealed class ControllableTimeProvider(DateTimeOffset? initialTime = null) : TimeProvider
{
    private DateTimeOffset _utcNow = initialTime ?? new DateTimeOffset(2026, 11, 24, 0, 0, 0, TimeSpan.Zero);
    private readonly List<ControllableTimer> _timers = [];
    private readonly object _lock = new();

    public override DateTimeOffset GetUtcNow() => _utcNow;

    public void Advance(TimeSpan delta)
    {
        List<ControllableTimer> dueTimers;
        lock (_lock)
        {
            _utcNow += delta;
            dueTimers = _timers.Where(t => t.IsDue(_utcNow)).ToList();
        }

        foreach (var timer in dueTimers)
        {
            timer.Trigger();
        }
    }

    public int ActiveTimerCount
    {
        get
        {
            lock (_lock)
            {
                return _timers.Count;
            }
        }
    }

    public event Action<TimeSpan>? OnTimerCreated;

    public async Task WaitForTimerArmedAsync(TimeSpan? expectedDue = null, CancellationToken ct = default)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_lock)
        {
            if (expectedDue == null)
            {
                if (_timers.Count > 0)
                {
                    return;
                }
            }
            else
            {
                if (_timers.Any(t => t.InitialDueTime == expectedDue.Value))
                {
                    return;
                }
            }

            Action<TimeSpan>? handler = null;
            handler = due =>
            {
                if (expectedDue == null || due == expectedDue.Value)
                {
                    OnTimerCreated -= handler;
                    tcs.TrySetResult();
                }
            };
            OnTimerCreated += handler;
        }

        using var reg = ct.Register(() => tcs.TrySetCanceled(ct));
        await tcs.Task;
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ControllableTimer(this, callback, state, dueTime, period);
        lock (_lock)
        {
            _timers.Add(timer);
        }
        OnTimerCreated?.Invoke(dueTime);
        return timer;
    }

    private void RemoveTimer(ControllableTimer timer)
    {
        lock (_lock)
        {
            _timers.Remove(timer);
        }
    }

    private sealed class ControllableTimer : ITimer
    {
        private readonly ControllableTimeProvider _provider;
        private readonly TimerCallback _callback;
        private readonly object? _state;
        private DateTimeOffset? _dueTime;
        private TimeSpan _period;
        private bool _disposed;
        private readonly object _timerLock = new();

        public TimeSpan InitialDueTime { get; }

        public ControllableTimer(ControllableTimeProvider provider, TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            _provider = provider;
            _callback = callback;
            _state = state;
            _period = period;
            InitialDueTime = dueTime;
            Schedule(dueTime);
        }

        private void Schedule(TimeSpan dueTime)
        {
            if (dueTime == Timeout.InfiniteTimeSpan)
            {
                _dueTime = null;
            }
            else
            {
                _dueTime = _provider._utcNow + dueTime;
            }
        }

        public bool IsDue(DateTimeOffset now)
        {
            lock (_timerLock)
            {
                return !_disposed && _dueTime.HasValue && now >= _dueTime.Value;
            }
        }

        public void Trigger()
        {
            lock (_timerLock)
            {
                if (_disposed)
                {
                    return;
                }
                if (_period > TimeSpan.Zero && _period != Timeout.InfiniteTimeSpan)
                {
                    _dueTime = _provider._utcNow + _period;
                }
                else
                {
                    _dueTime = null;
                }
            }

            _callback(_state);
        }

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (_timerLock)
            {
                if (_disposed)
                {
                    return false;
                }
                _period = period;
                Schedule(dueTime);
                return true;
            }
        }

        public void Dispose()
        {
            lock (_timerLock)
            {
                if (_disposed)
                {
                    return;
                }
                _disposed = true;
                _dueTime = null;
            }
            _provider.RemoveTimer(this);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
