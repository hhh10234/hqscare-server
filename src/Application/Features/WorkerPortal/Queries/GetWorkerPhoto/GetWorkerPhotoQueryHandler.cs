using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using MediatR;
using Microsoft.Extensions.Logging;

namespace HQSCare.Application.Features.WorkerPortal.Queries.GetWorkerPhoto;

internal sealed class GetWorkerPhotoQueryHandler(
    IWorkerPhotoReadAuthorizer readAuthorizer,
    IFileStorage fileStorage,
    ICurrentUser currentUser,
    ILogger<GetWorkerPhotoQueryHandler> logger,
    IWorkerPortalRateLimiter? rateLimiter = null)
    : IRequestHandler<GetWorkerPhotoQuery, Result<WorkerPhotoStreamResponse>>
{
    public async Task<Result<WorkerPhotoStreamResponse>> Handle(
        GetWorkerPhotoQuery request,
        CancellationToken ct)
    {
        if (currentUser.ActorContext is not WorkerTaskActorContext workerActor)
        {
            return Result.Failure<WorkerPhotoStreamResponse>(WorkerPortalErrors.CredentialRejected);
        }

        if (workerActor.TaskId != request.TaskId)
        {
            return Result.Failure<WorkerPhotoStreamResponse>(CareTaskErrors.NotFound(request.TaskId));
        }

        var authResult = await readAuthorizer.AuthorizePrivatePhotoReadAsync(workerActor, request.PhotoId, ct);
        if (authResult.IsFailure)
        {
            return Result.Failure<WorkerPhotoStreamResponse>(authResult.Error);
        }

        var target = authResult.Value;

        IAsyncDisposable? downloadLease = null;
        if (rateLimiter is not null)
        {
            var leaseResult = await rateLimiter.TryAcquireWorkerPhotoReadLeaseAsync(
                workerActor.SessionId,
                request.TaskId,
                ct);
            if (leaseResult.IsFailure)
            {
                return Result.Failure<WorkerPhotoStreamResponse>(leaseResult.Error);
            }

            downloadLease = leaseResult.Value;
        }

        Stream? stream = null;
        var ownershipTransferred = false;
        try
        {
            try
            {
                stream = await fileStorage.OpenReadAsync(target.StorageKey, ct);
            }
            catch (FileNotFoundException)
            {
                if (logger.IsEnabled(LogLevel.Warning))
                {
                    logger.LogWarning(
                        "Physical blob missing for Task {TaskId}, Photo {PhotoId}.",
                        request.TaskId,
                        request.PhotoId);
                }

                return Result.Failure<WorkerPhotoStreamResponse>(CareTaskErrors.NotFound(request.TaskId));
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or HttpRequestException)
            {
                if (logger.IsEnabled(LogLevel.Error))
                {
                    logger.LogError(
                        "Storage outage opening photo stream for Task {TaskId}, Photo {PhotoId}. ErrorType: {ErrorType}.",
                        request.TaskId,
                        request.PhotoId,
                        ex.GetType().Name);
                }

                return Result.Failure<WorkerPhotoStreamResponse>(StorageErrors.BlobUnavailable);
            }

            ct.ThrowIfCancellationRequested();

            var fileSize = stream.CanSeek ? stream.Length : 0L;
            var wrappedStream = downloadLease is null ? stream : new LeasedPhotoReadStream(stream, downloadLease);
            var dto = new WorkerPhotoStreamResponse(
                wrappedStream,
                target.ContentType,
                target.FileName,
                fileSize);

            ownershipTransferred = true;
            return Result.Success(dto);
        }
        finally
        {
            if (!ownershipTransferred)
            {
                if (stream is not null)
                {
                    await stream.DisposeAsync();
                }

                if (downloadLease is not null)
                {
                    await downloadLease.DisposeAsync();
                }
            }
        }
    }

    private sealed class LeasedPhotoReadStream(Stream inner, IAsyncDisposable lease) : Stream
    {
        private int _disposed;

        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => inner.CanWrite;
        public override long Length => inner.Length;
        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override void Flush() => inner.Flush();
        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);
        public override int Read(Span<byte> buffer) => inner.Read(buffer);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => inner.ReadAsync(buffer, offset, count, cancellationToken);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => inner.ReadAsync(buffer, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);
        public override void SetLength(long value) => inner.SetLength(value);
        public override void Write(byte[] buffer, int offset, int count) => inner.Write(buffer, offset, count);
        public override async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                await DisposeBothAsync().ConfigureAwait(false);
            }

            await base.DisposeAsync().ConfigureAwait(false);
            GC.SuppressFinalize(this);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                inner.Dispose();
                if (lease is IDisposable syncLease)
                {
                    syncLease.Dispose();
                }
                else
                {
                    _ = ReleaseLeaseFallbackAsync(lease);
                }
            }

            base.Dispose(disposing);
        }

        private static async Task ReleaseLeaseFallbackAsync(IAsyncDisposable lease)
        {
            try
            {
                await lease.DisposeAsync().ConfigureAwait(false);
            }
            catch
            {
                // Best-effort lease cleanup in synchronous Dispose fallback.
            }
        }

        private async ValueTask DisposeBothAsync()
        {
            try
            {
                await inner.DisposeAsync().ConfigureAwait(false);
            }
            finally
            {
                await lease.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
