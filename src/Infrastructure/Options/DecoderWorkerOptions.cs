namespace HQSCare.Infrastructure.Options;

/// <summary>
/// Configuration options for the out-of-process decoder worker pool and supervisor.
/// </summary>
public sealed class DecoderWorkerOptions
{
    public const string SectionName = "DecoderWorker";

    private int _maxConcurrentWorkers = 5;
    private int _maxQueueLength = 10;
    private TimeSpan _hardTimeout = TimeSpan.FromSeconds(2.0);
    private TimeSpan _exitReaperTimeout = TimeSpan.FromMilliseconds(500);
    private TimeSpan _queueTimeout = TimeSpan.FromSeconds(1.0);

    /// <summary>
    /// File path to the worker executable (HQSCare.DecoderWorker.exe).
    /// </summary>
    public string ExecutablePath { get; set; } = string.Empty;

    /// <summary>
    /// Optional command-line arguments prefix prepended before IPC pipe parameters.
    /// </summary>
    public string? ArgumentsPrefix { get; set; }

    /// <summary>
    /// Maximum concurrent worker processes (ceiling: 5, range: [1, 5]).
    /// </summary>
    public int MaxConcurrentWorkers
    {
        get => _maxConcurrentWorkers;
        set => _maxConcurrentWorkers = Math.Clamp(value, 1, 5);
    }

    /// <summary>
    /// Maximum queued requests waiting for an available worker slot (ceiling: 10, range: [1, 10]).
    /// </summary>
    public int MaxQueueLength
    {
        get => _maxQueueLength;
        set => _maxQueueLength = Math.Clamp(value, 1, 10);
    }

    /// <summary>
    /// End-to-end hard deadline from process launch through framing completion (range: (0, 2.0s]).
    /// </summary>
    public TimeSpan HardTimeout
    {
        get => _hardTimeout;
        set => _hardTimeout = (value > TimeSpan.Zero && value <= TimeSpan.FromSeconds(2.0))
            ? value
            : TimeSpan.FromSeconds(2.0);
    }

    /// <summary>
    /// Maximum time allowed for single-request process exit before slot quarantine (range: (0, 500ms]).
    /// </summary>
    public TimeSpan ExitReaperTimeout
    {
        get => _exitReaperTimeout;
        set => _exitReaperTimeout = (value > TimeSpan.Zero && value <= TimeSpan.FromMilliseconds(500))
            ? value
            : TimeSpan.FromMilliseconds(500);
    }

    /// <summary>
    /// Maximum time a queued request waits for an available permit before failing with Storage.DecoderBusy (range: (0, 1.0s]).
    /// </summary>
    public TimeSpan QueueTimeout
    {
        get => _queueTimeout;
        set => _queueTimeout = (value > TimeSpan.Zero && value <= TimeSpan.FromSeconds(1.0))
            ? value
            : TimeSpan.FromSeconds(1.0);
    }

    /// <summary>
    /// Resolves the effective worker executable path, falling back to workers/decoder/HQSCare.DecoderWorker.exe on Windows
    /// or workers/decoder/HQSCare.DecoderWorker (apphost) / HQSCare.DecoderWorker.dll on POSIX platforms.
    /// </summary>
    public string GetResolvedExecutablePath()
    {
        if (!string.IsNullOrWhiteSpace(ExecutablePath))
        {
            return ExecutablePath;
        }

        var decoderDirectory = Path.Combine(AppContext.BaseDirectory, "workers", "decoder");
        if (OperatingSystem.IsWindows())
        {
            return Path.Combine(decoderDirectory, "HQSCare.DecoderWorker.exe");
        }

        var apphostPath = Path.Combine(decoderDirectory, "HQSCare.DecoderWorker");
        return File.Exists(apphostPath)
            ? apphostPath
            : Path.Combine(decoderDirectory, "HQSCare.DecoderWorker.dll");
    }
}
