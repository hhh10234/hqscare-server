using HQSCare.Application.Common.Interfaces;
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
    private const int PrefixLength = 12;
    private const long MinPhotoBytes = 1024L;
    private const long MaxPhotoBytes = 10L * 1024 * 1024;
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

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

        var prefixResult = await request.FileSource.ReadPrefixAsync(PrefixLength, ct);
        if (prefixResult.IsFailure)
        {
            return Result.Failure<UploadWorkerPhotoResult>(prefixResult.Error);
        }

        if (!HasValidImageMagicHeader(prefixResult.Value))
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
        var safeFileName = NormalizeFileName(buffered.FileName);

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

    private static bool HasValidImageMagicHeader(byte[] prefix)
    {
        if (prefix.Length < PrefixLength)
        {
            return false;
        }

        if (prefix[0] == 0xFF && prefix[1] == 0xD8 && prefix[2] == 0xFF)
        {
            return true;
        }

        if (prefix.AsSpan(0, PngSignature.Length).SequenceEqual(PngSignature))
        {
            return true;
        }

        // RIFF....WEBP
        return prefix[0] == (byte)'R'
               && prefix[1] == (byte)'I'
               && prefix[2] == (byte)'F'
               && prefix[3] == (byte)'F'
               && prefix[8] == (byte)'W'
               && prefix[9] == (byte)'E'
               && prefix[10] == (byte)'B'
               && prefix[11] == (byte)'P';
    }

    private static string NormalizeFileName(string rawFileName)
    {
        var stripped = Path.GetFileName(rawFileName?.Trim() ?? string.Empty);
        if (string.IsNullOrWhiteSpace(stripped))
        {
            return "photo.bin";
        }

        return stripped.Length <= Attachment.MaxFileNameLength
            ? stripped
            : stripped[..Attachment.MaxFileNameLength];
    }
}
