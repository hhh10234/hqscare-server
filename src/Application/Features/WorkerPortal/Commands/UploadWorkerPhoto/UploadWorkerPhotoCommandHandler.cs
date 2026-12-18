using HQSCare.Application.Common.Helpers;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using MediatR;
using Microsoft.Extensions.Logging;

namespace HQSCare.Application.Features.WorkerPortal.Commands.UploadWorkerPhoto;

internal sealed class UploadWorkerPhotoCommandHandler(
    IIngressUploadConcurrencyGate concurrencyGate,
    IWorkerPhotoUploadCoordinator uploadCoordinator,
    IImageValidator imageValidator,
    IFileStorage fileStorage,
    ICurrentUser currentUser,
    ILogger<UploadWorkerPhotoCommandHandler> logger)
    : IRequestHandler<UploadWorkerPhotoCommand, Result<UploadWorkerPhotoResult>>
{
    private const long MinPhotoBytes = 1024L;
    private const long MaxPhotoBytes = 10L * 1024 * 1024;

    public async Task<Result<UploadWorkerPhotoResult>> Handle(
        UploadWorkerPhotoCommand request,
        CancellationToken ct)
    {
        if (currentUser.ActorContext is not WorkerTaskActorContext workerActor)
        {
            return Result.Failure<UploadWorkerPhotoResult>(WorkerPortalErrors.CredentialRejected);
        }

        if (workerActor.TaskId != request.TaskId)
        {
            return Result.Failure<UploadWorkerPhotoResult>(CareTaskErrors.NotFound(request.TaskId));
        }

        var normalizedIdemKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
            ? null
            : request.IdempotencyKey.Trim();
        if (normalizedIdemKey is { Length: > TaskPhotoUploadReservation.MaxIdempotencyKeyLength })
        {
            return Result.Failure<UploadWorkerPhotoResult>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var gateResult = await concurrencyGate.TryEnterAsync(ct);
        if (gateResult.IsFailure)
        {
            return Result.Failure<UploadWorkerPhotoResult>(gateResult.Error);
        }

        await using var gatePermit = gateResult.Value;

        var prefixResult = await request.FileSource.ReadPrefixAsync(PhotoBinaryHeaderHelper.MagicPrefixBytes, ct);
        if (prefixResult.IsFailure)
        {
            return Result.Failure<UploadWorkerPhotoResult>(prefixResult.Error);
        }

        var prefix = prefixResult.Value;
        if (prefix.Length < PhotoBinaryHeaderHelper.MagicPrefixBytes ||
            !PhotoBinaryHeaderHelper.HasValidImageMagicHeader(prefix))
        {
            return Result.Failure<UploadWorkerPhotoResult>(CareTaskErrors.PhotoAttachment.InvalidBinaryFormat);
        }

        var attemptKey = Guid.NewGuid();
        var acquireResult = await uploadCoordinator.AcquireWorkerUploadLeaseAsync(
            new WorkerUploadLeaseRequest(
                request.TaskId,
                workerActor.WorkerId,
                workerActor.SessionId,
                workerActor.Generation,
                MaxPhotoBytes,
                normalizedIdemKey,
                attemptKey),
            ct);
        if (acquireResult.IsFailure)
        {
            return Result.Failure<UploadWorkerPhotoResult>(acquireResult.Error);
        }

        var lease = acquireResult.Value;

        var bufferResult = await request.FileSource.BufferAndHashAsync(ct);
        if (bufferResult.IsFailure)
        {
            if (!lease.IsCommittedReplay)
            {
                await AbortOrFenceSafeAsync(lease.ReservationId, lease.LeaseToken, ct);
            }

            return Result.Failure<UploadWorkerPhotoResult>(bufferResult.Error);
        }

        await using var buffered = bufferResult.Value;

        if (lease.IsCommittedReplay)
        {
            if (!string.Equals(buffered.Sha256Hex, lease.ExistingSha256Hex, StringComparison.OrdinalIgnoreCase)
                || lease.ExistingAttachment is null)
            {
                return Result.Failure<UploadWorkerPhotoResult>(CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch);
            }

            return Result.Success(new UploadWorkerPhotoResult(lease.ExistingAttachment, IsIdempotentReplay: true));
        }

        if (buffered.FileSize < MinPhotoBytes
            || buffered.FileSize > MaxPhotoBytes
            || buffered.Content.Length != buffered.FileSize)
        {
            await AbortOrFenceSafeAsync(lease.ReservationId, lease.LeaseToken, ct);
            return Result.Failure<UploadWorkerPhotoResult>(CareTaskErrors.PhotoAttachment.InvalidBinaryFormat);
        }

        buffered.Content.Position = 0;
        var validationResult = await imageValidator.ValidateAsync(buffered.Content, buffered.ContentType, ct);
        if (validationResult.IsFailure)
        {
            await AbortOrFenceSafeAsync(lease.ReservationId, lease.LeaseToken, ct);
            return Result.Failure<UploadWorkerPhotoResult>(validationResult.Error);
        }

        var validated = validationResult.Value;
        var safeFileName = PhotoBinaryHeaderHelper.NormalizeFileName(buffered.FileName);

        try
        {
            buffered.Content.Position = 0;
            await fileStorage.UploadAsync(buffered.Content, lease.StorageKey, validated.MimeType, ct);
        }
        catch (Exception ex) when (IsTransientStorageException(ex))
        {
            if (logger.IsEnabled(LogLevel.Error))
            {
                logger.LogError(
                    "Worker photo blob upload failed for Task {TaskId}, Attempt {AttemptKey}, ErrorType {ErrorType}.",
                    request.TaskId,
                    lease.AttemptKey,
                    ex.GetType().Name);
            }

            await AbortOrFenceSafeAsync(lease.ReservationId, lease.LeaseToken, ct);
            return Result.Failure<UploadWorkerPhotoResult>(StorageErrors.BlobUnavailable);
        }

        var finalizeResult = await uploadCoordinator.FinalizeWorkerUploadAsync(
            new WorkerPhotoFinalizeRequest(
                lease.ReservationId,
                lease.LeaseToken,
                request.TaskId,
                workerActor.WorkerId,
                workerActor.SessionId,
                workerActor.Generation,
                lease.StorageKey,
                safeFileName,
                validated.MimeType,
                buffered.FileSize,
                validated.Width,
                validated.Height,
                buffered.Sha256Hex,
                string.Empty),
            ct);
        if (finalizeResult.IsFailure)
        {
            return Result.Failure<UploadWorkerPhotoResult>(finalizeResult.Error);
        }

        return Result.Success(new UploadWorkerPhotoResult(
            finalizeResult.Value.Attachment,
            finalizeResult.Value.IsIdempotentReplay));
    }

    private async Task AbortOrFenceSafeAsync(Guid reservationId, Guid leaseToken, CancellationToken ct)
    {
        try
        {
            await uploadCoordinator.AbortOrFenceWorkerUploadAsync(reservationId, leaseToken, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning(
                    "AbortOrFence failed for Reservation {ReservationId} with {ErrorType}.",
                    reservationId,
                    ex.GetType().Name);
            }
        }
    }

    private static bool IsTransientStorageException(Exception ex)
        => ex is IOException or TimeoutException or HttpRequestException
           || ex.InnerException is IOException or TimeoutException or HttpRequestException;

}
