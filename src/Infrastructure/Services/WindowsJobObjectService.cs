using System.Runtime.InteropServices;

namespace HQSCare.Infrastructure.Services;

/// <summary>
/// Production implementation of <see cref="IJobObjectService"/> using Win32 kernel32.dll P/Invoke APIs.
/// Configures hard 512MB committed memory limit (JOB_OBJECT_LIMIT_JOB_MEMORY) and JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE.
/// </summary>
public sealed class WindowsJobObjectService : IJobObjectService
{
    private const int JobObjectExtendedLimitInformation = 9;
    private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x00002000;
    private const uint JOB_OBJECT_LIMIT_JOB_MEMORY = 0x00000200;

    public IntPtr CreateJobObject(string? name = null)
    {
        if (!OperatingSystem.IsWindows() || RuntimeInformation.ProcessArchitecture != Architecture.X64)
        {
            return IntPtr.Zero;
        }

        var jobHandle = CreateJobObjectNative(IntPtr.Zero, name);
        if (jobHandle == IntPtr.Zero)
        {
            throw new InvalidOperationException($"CreateJobObject failed with Win32 error code: {Marshal.GetLastWin32Error()}");
        }

        var limitInfo = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            BasicLimitInformation = new JOBOBJECT_BASIC_LIMIT_INFORMATION
            {
                LimitFlags = JOB_OBJECT_LIMIT_JOB_MEMORY | JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            },
            JobMemoryLimit = new UIntPtr(512UL * 1024 * 1024) // 512 MiB Virtual Committed Memory limit
        };

        var structSize = (uint)Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
        var buffer = Marshal.AllocHGlobal((int)structSize);

        try
        {
            Marshal.StructureToPtr(limitInfo, buffer, false);
            var success = SetInformationJobObjectNative(
                jobHandle,
                JobObjectExtendedLimitInformation,
                buffer,
                structSize);

            if (!success)
            {
                CloseHandle(jobHandle);
                throw new InvalidOperationException($"SetInformationJobObject failed with Win32 error code: {Marshal.GetLastWin32Error()}");
            }

            return jobHandle;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public bool AssignProcessToJobObject(IntPtr jobHandle, IntPtr processHandle)
    {
        if (!OperatingSystem.IsWindows() || jobHandle == IntPtr.Zero || processHandle == IntPtr.Zero)
        {
            return false;
        }

        return AssignProcessToJobObjectNative(jobHandle, processHandle);
    }

    public bool CloseHandle(IntPtr handle)
    {
        if (handle == IntPtr.Zero || !OperatingSystem.IsWindows())
        {
            return false;
        }

        return CloseHandleNative(handle);
    }

    #region Win32 P/Invoke & Structures

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryLimit;
        public UIntPtr PeakJobMemoryLimit;
    }

    [DllImport("kernel32.dll", EntryPoint = "CreateJobObjectW", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateJobObjectNative(IntPtr lpJobAttributes, string? lpName);

    [DllImport("kernel32.dll", EntryPoint = "SetInformationJobObject", SetLastError = true)]
    private static extern bool SetInformationJobObjectNative(
        IntPtr hJob,
        int JobObjectInfoClass,
        IntPtr lpJobObjectInfo,
        uint cbJobObjectInfoLength);

    [DllImport("kernel32.dll", EntryPoint = "AssignProcessToJobObject", SetLastError = true)]
    private static extern bool AssignProcessToJobObjectNative(IntPtr hJob, IntPtr hProcess);

    [DllImport("kernel32.dll", EntryPoint = "CloseHandle", SetLastError = true)]
    private static extern bool CloseHandleNative(IntPtr hObject);

    #endregion
}
