using System.Collections.Concurrent;

namespace HQSCare.Infrastructure.Services;

/// <summary>
/// POSIX no-op containment service satisfying <see cref="IJobObjectService"/> on non-Windows platforms
/// where process teardown relies on process killing and ulimit/container cgroups.
/// </summary>
internal sealed class PosixProcessContainmentService : IJobObjectService
{
    private int _nextHandle;
    private readonly ConcurrentDictionary<IntPtr, byte> _activeHandles = new();

    /// <inheritdoc />
    public IntPtr CreateJobObject(string? name = null)
    {
        var id = Interlocked.Increment(ref _nextHandle);
        var handle = new IntPtr(id);
        _activeHandles.TryAdd(handle, 0);
        return handle;
    }

    /// <inheritdoc />
    public bool AssignProcessToJobObject(IntPtr jobHandle, IntPtr processHandle) =>
        jobHandle != IntPtr.Zero && processHandle != IntPtr.Zero && _activeHandles.ContainsKey(jobHandle);

    /// <inheritdoc />
    public bool CloseHandle(IntPtr handle) =>
        handle != IntPtr.Zero && _activeHandles.TryRemove(handle, out _);
}
