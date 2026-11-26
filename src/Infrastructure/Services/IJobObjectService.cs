namespace HQSCare.Infrastructure.Services;

/// <summary>
/// Abstraction for operating system containment via Windows Job Objects.
/// </summary>
public interface IJobObjectService
{
    /// <summary>
    /// Creates or opens a Windows Job Object configured with virtual committed memory limits and kill-on-close.
    /// </summary>
    /// <param name="name">Optional job object name.</param>
    /// <returns>Native job object handle.</returns>
    IntPtr CreateJobObject(string? name = null);

    /// <summary>
    /// Assigns a native process handle to an existing Job Object.
    /// </summary>
    /// <param name="jobHandle">Native job object handle.</param>
    /// <param name="processHandle">Native process handle.</param>
    /// <returns><c>true</c> if successfully assigned; otherwise, <c>false</c>.</returns>
    bool AssignProcessToJobObject(IntPtr jobHandle, IntPtr processHandle);

    /// <summary>
    /// Closes an open native Job Object handle.
    /// </summary>
    /// <param name="handle">Job object handle.</param>
    /// <returns><c>true</c> if successfully closed; otherwise, <c>false</c>.</returns>
    bool CloseHandle(IntPtr handle);
}
