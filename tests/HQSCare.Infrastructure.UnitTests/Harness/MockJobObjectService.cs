using HQSCare.Infrastructure.Services;

namespace HQSCare.Infrastructure.UnitTests.Harness;

/// <summary>
/// Controllable in-memory test double for <see cref="IJobObjectService"/> allowing
/// deterministic simulation of Windows Job Object creation, assignment success/failure,
/// and containment validation without P/Invoke into kernel32.dll.
/// </summary>
internal sealed class MockJobObjectService : IJobObjectService
{
    private readonly object _lock = new();
    private int _nextJobHandle = 5000;
    private int _closeHandleCallCount;

    public List<IntPtr> CreatedJobs { get; } = [];

    public List<(IntPtr JobHandle, IntPtr ProcessHandle)> AssignedProcesses { get; } = [];

    public bool ShouldFailAssign { get; set; }

    public bool ShouldFailCreate { get; set; }

    public bool ShouldFailClose { get; set; }

    public bool ShouldThrowOnClose { get; set; }

    public List<IntPtr> ClosedHandles { get; } = [];

    public int CloseHandleCallCount => Volatile.Read(ref _closeHandleCallCount);

    public IntPtr CreateJobObject(string? name = null)
    {
        if (ShouldFailCreate)
        {
            throw new InvalidOperationException("Simulated Win32 CreateJobObject failure.");
        }

        var handle = new IntPtr(Interlocked.Increment(ref _nextJobHandle));
        lock (_lock)
        {
            CreatedJobs.Add(handle);
        }
        return handle;
    }

    public bool AssignProcessToJobObject(IntPtr jobHandle, IntPtr processHandle)
    {
        if (ShouldFailAssign)
        {
            return false;
        }

        lock (_lock)
        {
            AssignedProcesses.Add((jobHandle, processHandle));
        }
        return true;
    }

    /// <summary>
    /// Closes an open native Job Object handle per HOW §2 Bước 3 contract.
    /// Tracks outcome, invocation count, and simulates Win32 kernel return values or faults.
    /// Returns bool per approved IJobObjectService contract.
    /// </summary>
    public bool CloseHandle(IntPtr handle)
    {
        Interlocked.Increment(ref _closeHandleCallCount);
        lock (_lock)
        {
            ClosedHandles.Add(handle);
        }

        if (ShouldThrowOnClose)
        {
            throw new InvalidOperationException("Simulated Win32 CloseHandle native failure.");
        }

        if (ShouldFailClose)
        {
            return false;
        }

        lock (_lock)
        {
            CreatedJobs.Remove(handle);
        }
        return true;
    }
}
