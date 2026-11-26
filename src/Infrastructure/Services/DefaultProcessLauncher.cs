using System.Diagnostics;

namespace HQSCare.Infrastructure.Services;

/// <summary>
/// Production implementation of <see cref="IProcessLauncher"/> utilizing <see cref="System.Diagnostics.Process"/>.
/// </summary>
public sealed class DefaultProcessLauncher : IProcessLauncher
{
    public IProcessHandle Start(string executablePath, string arguments)
    {
        var launchFileName = executablePath;
        var launchArguments = arguments;
        if (executablePath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            launchFileName = "dotnet";
            launchArguments = string.IsNullOrWhiteSpace(arguments)
                ? $"\"{executablePath}\""
                : $"\"{executablePath}\" {arguments}";
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = launchFileName,
            Arguments = launchArguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = false,
            RedirectStandardOutput = false,
            RedirectStandardError = false
        };

        var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"Failed to start process '{executablePath}'.");

        return new ProcessHandle(process, arguments);
    }

    private sealed class ProcessHandle(Process process, string arguments) : IProcessHandle
    {
        private volatile bool _disposed;

        public int Id => process.Id;

        public string Arguments { get; } = arguments ?? string.Empty;

        public IntPtr Handle => process.Handle;

        public bool HasExited
        {
            get
            {
                try
                {
                    return !_disposed && process.HasExited;
                }
                catch
                {
                    return false;
                }
            }
        }

        public void Kill(bool entireProcessTree = true)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree);
                }
            }
            catch
            {
                // Best-effort kill
            }
        }

        public async Task WaitForExitAsync(CancellationToken ct = default)
        {
            try
            {
                await process.WaitForExitAsync(ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                // If process already exited or access denied
            }
        }

        public IDisposable RegisterExitCallback(Action callback)
        {
            ArgumentNullException.ThrowIfNull(callback);

            var state = 0; // 0 = active, 1 = invoked/disposed
            EventHandler? handler = null;

            void InvokeOnce()
            {
                if (Interlocked.Exchange(ref state, 1) == 0)
                {
                    try
                    {
                        callback();
                    }
                    catch
                    {
                        // Best-effort exit callback notification
                    }
                }
            }

            handler = (_, _) =>
            {
                try
                {
                    process.Exited -= handler;
                }
                catch
                {
                }
                InvokeOnce();
            };

            try
            {
                if (_disposed)
                {
                    return NoOpDisposable.Instance;
                }

                process.EnableRaisingEvents = true;
                process.Exited += handler;
            }
            catch
            {
                if (HasExited)
                {
                    InvokeOnce();
                }
                return NoOpDisposable.Instance;
            }

            // Re-check HasExited after attaching Exited handler to prevent lost wakeup
            if (HasExited)
            {
                try
                {
                    process.Exited -= handler;
                }
                catch
                {
                }
                InvokeOnce();
                return NoOpDisposable.Instance;
            }

            return new ExitCallbackRegistration(process, handler, () => Interlocked.Exchange(ref state, 1));
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                process.Dispose();
            }
        }

        private sealed class ExitCallbackRegistration(Process process, EventHandler? handler, Action cancel) : IDisposable
        {
            public void Dispose()
            {
                cancel();
                try
                {
                    process.Exited -= handler;
                }
                catch
                {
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
    }
}
