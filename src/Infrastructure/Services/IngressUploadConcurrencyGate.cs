using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Infrastructure.Services;

/// <summary>
/// Bounds concurrent streaming photo upload requests on ingress before buffering or leasing quota,
/// returning <see cref="StorageErrors.IngressBusy"/> when permits are saturated.
/// </summary>
public sealed class IngressUploadConcurrencyGate : IIngressUploadConcurrencyGate, IDisposable
{
    private const int DefaultMaxConcurrentUploads = 10;
    private static readonly TimeSpan DefaultAcquireTimeout = TimeSpan.FromMilliseconds(100);

    private readonly SemaphoreSlim _semaphore = new(DefaultMaxConcurrentUploads, DefaultMaxConcurrentUploads);
    private bool _disposed;

    public async Task<Result<IAsyncDisposable>> TryEnterAsync(CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ct.ThrowIfCancellationRequested();

        if (!await _semaphore.WaitAsync(DefaultAcquireTimeout, ct))
        {
            return Result.Failure<IAsyncDisposable>(StorageErrors.IngressBusy);
        }

        return Result.Success<IAsyncDisposable>(new GatePermit(_semaphore));
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _semaphore.Dispose();
        }
    }

    private sealed class GatePermit(SemaphoreSlim semaphore) : IAsyncDisposable
    {
        private int _released;

        public ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                semaphore.Release();
            }

            return ValueTask.CompletedTask;
        }
    }
}
