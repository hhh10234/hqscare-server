namespace HQSCare.Infrastructure.Services;

/// <summary>
/// Abstraction for spawning and supervising worker operating system processes.
/// </summary>
public interface IProcessLauncher
{
    /// <summary>
    /// Starts a process with the specified executable path and arguments.
    /// </summary>
    /// <param name="executablePath">Path to executable.</param>
    /// <param name="arguments">Command line arguments.</param>
    /// <returns>Handle to the spawned process.</returns>
    IProcessHandle Start(string executablePath, string arguments);
}

/// <summary>
/// Abstraction for a running or terminated operating system process.
/// </summary>
public interface IProcessHandle : IDisposable
{
    /// <summary>
    /// Operating system process identifier.
    /// </summary>
    int Id { get; }

    /// <summary>
    /// Command line arguments passed when launching the process.
    /// </summary>
    string Arguments { get; }

    /// <summary>
    /// Native operating system process handle.
    /// </summary>
    IntPtr Handle { get; }

    /// <summary>
    /// Indicates whether the associated process has terminated.
    /// </summary>
    bool HasExited { get; }

    /// <summary>
    /// Immediately stops the associated process.
    /// </summary>
    /// <param name="entireProcessTree"><c>true</c> to terminate the process and its descendants; otherwise, <c>false</c>.</param>
    void Kill(bool entireProcessTree = true);

    /// <summary>
    /// Waits asynchronously for the process to exit.
    /// </summary>
    /// <param name="ct">Cancellation token.</param>
    Task WaitForExitAsync(CancellationToken ct = default);

    /// <summary>
    /// Registers a callback invoked when the process exits, or immediately if it has already exited.
    /// Disposing the returned handle unregisters the callback.
    /// </summary>
    /// <param name="callback">Callback to invoke on process exit.</param>
    /// <returns>A registration handle that detaches the callback when disposed.</returns>
    IDisposable RegisterExitCallback(Action callback);
}
