using System.Data.Common;
using HQSCare.Application.Common.Helpers;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Findings.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using Microsoft.Extensions.Logging;

namespace HQSCare.Application.Features.Findings.Commands.UploadFindingPhoto;

internal sealed class UploadFindingPhotoCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IFindingRepository findingRepository,
    IAttachmentRepository attachmentRepository,
    IIngressUploadConcurrencyGate concurrencyGate,
    IFindingPhotoUploadLeaseService leaseService,
    IImageValidator imageValidator,
    IFileStorage fileStorage,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    ILogger<UploadFindingPhotoCommandHandler> logger)
    : IRequestHandler<UploadFindingPhotoCommand, Result<UploadFindingPhotoResult>>
{
    private const string FindingEntityType = "Finding";
    private const int MaxPhotosPerFinding = 10;

    public async Task<Result<UploadFindingPhotoResult>> Handle(
        UploadFindingPhotoCommand request,
        CancellationToken ct)
    {
        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<UploadFindingPhotoResult>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var finding = await findingRepository.GetByIdAsync(request.FindingId, ct);
        if (finding is null || finding.MemberOrchardId != orchard.Id)
        {
            return Result.Failure<UploadFindingPhotoResult>(FindingErrors.NotFound(request.FindingId));
        }

        if (finding.Status is FindingStatus.Resolved or FindingStatus.Cancelled)
        {
            return Result.Failure<UploadFindingPhotoResult>(finding.GetReadOnlyError());
        }

        var normalizedIdemKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
            ? null
            : request.IdempotencyKey.Trim();
        if (normalizedIdemKey is not null &&
            normalizedIdemKey.Length > TaskPhotoUploadReservation.MaxIdempotencyKeyLength)
        {
            return Result.Failure<UploadFindingPhotoResult>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        if (normalizedIdemKey is null)
        {
            var currentCount = await attachmentRepository.CountByEntityAndKindAsync(
                FindingEntityType,
                finding.Id,
                DocumentKind.FindingPhoto,
                ct);
            if (currentCount >= MaxPhotosPerFinding)
            {
                return Result.Failure<UploadFindingPhotoResult>(FindingErrors.TooManyPhotos);
            }
        }

        var gateResult = await concurrencyGate.TryEnterAsync(ct);
        if (gateResult.IsFailure)
        {
            return Result.Failure<UploadFindingPhotoResult>(gateResult.Error);
        }

        await using var gatePermit = gateResult.Value;

        var prefixResult = await request.FileSource.ReadPrefixAsync(PhotoBinaryHeaderHelper.MagicPrefixBytes, ct);
        if (prefixResult.IsFailure)
        {
            return Result.Failure<UploadFindingPhotoResult>(prefixResult.Error);
        }

        if (prefixResult.Value.Length < PhotoBinaryHeaderHelper.MagicPrefixBytes ||
            !PhotoBinaryHeaderHelper.HasValidImageMagicHeader(prefixResult.Value))
        {
            return Result.Failure<UploadFindingPhotoResult>(CareTaskErrors.PhotoAttachment.InvalidBinaryFormat);
        }

        var bufferResult = await request.FileSource.BufferAndHashAsync(ct);
        if (bufferResult.IsFailure)
        {
            return Result.Failure<UploadFindingPhotoResult>(bufferResult.Error);
        }

        await using var buffered = bufferResult.Value;
        if (buffered.FileSize <= 0)
        {
            return Result.Failure<UploadFindingPhotoResult>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var attemptKey = Guid.NewGuid();
        var leaseResult = await AcquireLeaseWithRecoveryAsync(
            orchard.Id,
            finding.Id,
            currentUser.Id,
            attemptKey,
            normalizedIdemKey,
            buffered.FileSize,
            ct);
        if (leaseResult.IsFailure)
        {
            return Result.Failure<UploadFindingPhotoResult>(leaseResult.Error);
        }

        var lease = leaseResult.Value;
        if (lease.IsReplayPending)
        {
            return await HandleIdempotentReplayAsync(finding.Id, currentUser.Id, normalizedIdemKey!, buffered, ct);
        }

        var reconcileResult = await leaseService.ReconcileActualSizeAsync(
            lease.ReservationId,
            lease.LeaseToken,
            buffered.FileSize,
            buffered.Sha256Hex,
            ct);
        if (reconcileResult.IsFailure)
        {
            await BestEffortReleaseLeaseAsync(lease.ReservationId, lease.LeaseToken, finding.Id);
            return Result.Failure<UploadFindingPhotoResult>(reconcileResult.Error);
        }

        buffered.Content.Position = 0;
        var validationResult = await imageValidator.ValidateAsync(buffered.Content, buffered.ContentType, ct);
        if (validationResult.IsFailure)
        {
            await BestEffortReleaseLeaseAsync(lease.ReservationId, lease.LeaseToken, finding.Id);
            return Result.Failure<UploadFindingPhotoResult>(validationResult.Error);
        }

        var validated = validationResult.Value;
        buffered.Content.Position = 0;
        try
        {
            await fileStorage.UploadAsync(buffered.Content, lease.StorageKey, validated.MimeType, ct);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or TimeoutException)
        {
            if (logger.IsEnabled(LogLevel.Error))
            {
                logger.LogError(
                    ex,
                    "Storage upload failed for Finding {FindingId}, StorageKey {StorageKey}.",
                    finding.Id,
                    lease.StorageKey);
            }

            await BestEffortTerminateAndReleaseAsync(lease.StorageKey, attemptKey, lease.ReservationId, lease.LeaseToken, finding.Id);
            return Result.Failure<UploadFindingPhotoResult>(StorageErrors.BlobUnavailable);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            await BestEffortTerminateAndReleaseAsync(lease.StorageKey, attemptKey, lease.ReservationId, lease.LeaseToken, finding.Id);
            return Result.Failure<UploadFindingPhotoResult>(StorageErrors.BlobUnavailable);
        }
        catch (OperationCanceledException)
        {
            await BestEffortTerminateAndReleaseAsync(lease.StorageKey, attemptKey, lease.ReservationId, lease.LeaseToken, finding.Id);
            throw;
        }

        var normalizedFileName = PhotoBinaryHeaderHelper.NormalizeFileName(buffered.FileName);
        var finalizeResult = await FinalizeWithRecoveryAsync(
            lease.ReservationId,
            lease.LeaseToken,
            finding.Id,
            currentUser.Id,
            attemptKey,
            buffered.Sha256Hex,
            buffered.FileSize,
            normalizedFileName,
            validated.MimeType,
            ct);
        if (finalizeResult.IsFailure)
        {
            if (!string.Equals(finalizeResult.Error.Code, StorageErrors.CommitAmbiguous.Code, StringComparison.Ordinal))
            {
                await BestEffortDeleteBlobAsync(lease.StorageKey);
                await BestEffortReleaseLeaseAsync(lease.ReservationId, lease.LeaseToken, finding.Id);
            }

            return Result.Failure<UploadFindingPhotoResult>(finalizeResult.Error);
        }

        var finalized = finalizeResult.Value;
        var dto = new FindingPhotoAttachmentResponse(
            finalized.AttachmentId,
            finding.Id,
            normalizedFileName,
            finalized.FileSize,
            validated.MimeType,
            validated.Width,
            validated.Height,
            timeProvider.GetUtcNow());

        return Result.Success(new UploadFindingPhotoResult(dto, IsIdempotentReplay: false));
    }

    private async Task<Result<UploadLeaseResult>> AcquireLeaseWithRecoveryAsync(
        Guid orchardId,
        Guid findingId,
        Guid ownerId,
        Guid attemptKey,
        string? idempotencyKey,
        long fileSize,
        CancellationToken ct)
    {
        try
        {
            return await leaseService.AcquireLeaseAsync(
                orchardId,
                findingId,
                ownerId,
                attemptKey,
                idempotencyKey,
                fileSize,
                ct);
        }
        catch (Exception ex) when (IsTransientDatabaseFault(ex))
        {
            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning(
                    ex,
                    "Transient DB fault acquiring upload lease for Finding {FindingId}, AttemptKey {AttemptKey}.",
                    findingId,
                    attemptKey);
            }

            var resolved = await leaseService.ResolveUploadAttemptAsync(
                findingId,
                ownerId,
                attemptKey,
                idempotencyKey,
                ct);
            if (resolved.IsFailure)
            {
                return Result.Failure<UploadLeaseResult>(resolved.Error);
            }

            var resolution = resolved.Value;
            if (!resolution.Found)
            {
                try
                {
                    return await leaseService.AcquireLeaseAsync(
                        orchardId,
                        findingId,
                        ownerId,
                        attemptKey,
                        idempotencyKey,
                        fileSize,
                        ct);
                }
                catch (Exception retryEx) when (IsTransientDatabaseFault(retryEx))
                {
                    if (logger.IsEnabled(LogLevel.Warning))
                    {
                        logger.LogWarning(
                            retryEx,
                            "Retry acquiring upload lease failed transiently for Finding {FindingId}, AttemptKey {AttemptKey}.",
                            findingId,
                            attemptKey);
                    }

                    return Result.Failure<UploadLeaseResult>(StorageErrors.DatabaseUnavailable);
                }
            }

            if (resolution.ReservationId.HasValue &&
                resolution.LeaseToken.HasValue &&
                resolution.Status is UploadReservationStatus.Committed or UploadReservationStatus.Referenced)
            {
                if (idempotencyKey is not null)
                {
                    return Result.Success(new UploadLeaseResult(
                        resolution.ReservationId.Value,
                        resolution.LeaseToken.Value,
                        attemptKey,
                        string.Empty,
                        IsReplayPending: true,
                        timeProvider.GetUtcNow().AddMinutes(30)));
                }

                return Result.Failure<UploadLeaseResult>(StorageErrors.CommitAmbiguous);
            }

            return Result.Failure<UploadLeaseResult>(StorageErrors.DatabaseUnavailable);
        }
    }

    private async Task<Result<FinalizeUploadResult>> FinalizeWithRecoveryAsync(
        Guid reservationId,
        Guid leaseToken,
        Guid findingId,
        Guid ownerId,
        Guid attemptKey,
        string sha256Hex,
        long fileSize,
        string fileName,
        string contentType,
        CancellationToken ct)
    {
        try
        {
            return await leaseService.FinalizeUploadAsync(
                reservationId,
                leaseToken,
                findingId,
                ownerId,
                attemptKey,
                sha256Hex,
                fileSize,
                fileName,
                contentType,
                ct);
        }
        catch (Exception ex) when (IsTransientDatabaseFault(ex))
        {
            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning(
                    ex,
                    "Transient DB fault finalizing upload reservation {ReservationId} for Finding {FindingId}.",
                    reservationId,
                    findingId);
            }

            return await leaseService.ResolveOrRetryFinalizeAsync(
                reservationId,
                leaseToken,
                findingId,
                ownerId,
                attemptKey,
                sha256Hex,
                fileSize,
                fileName,
                contentType,
                ct);
        }
    }

    private async Task<Result<UploadFindingPhotoResult>> HandleIdempotentReplayAsync(
        Guid findingId,
        Guid ownerId,
        string idempotencyKey,
        BufferedPhotoStream buffered,
        CancellationToken ct)
    {
        var verifyResult = await leaseService.VerifyIdempotentReplayAsync(
            findingId,
            ownerId,
            idempotencyKey,
            buffered.Sha256Hex,
            ct);
        if (verifyResult.IsFailure)
        {
            return Result.Failure<UploadFindingPhotoResult>(verifyResult.Error);
        }

        var existing = await attachmentRepository.GetByIdAndEntityAsync(
            verifyResult.Value,
            FindingEntityType,
            findingId,
            DocumentKind.FindingPhoto,
            ct);
        if (existing is null)
        {
            return Result.Failure<UploadFindingPhotoResult>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var (width, height) = PhotoBinaryHeaderHelper.TryReadImageDimensionsFromHeader(buffered.Content, existing.ContentType);
        var dto = new FindingPhotoAttachmentResponse(
            existing.Id,
            findingId,
            existing.FileName,
            existing.FileSize,
            existing.ContentType,
            width,
            height,
            existing.UploadedAt);

        return Result.Success(new UploadFindingPhotoResult(dto, IsIdempotentReplay: true));
    }

    private async Task BestEffortTerminateAndReleaseAsync(
        string storageKey,
        Guid attemptKey,
        Guid reservationId,
        Guid leaseToken,
        Guid findingId)
    {
        try
        {
            await fileStorage.TerminateAndFenceWriterAsync(storageKey, attemptKey, CancellationToken.None);
        }
        catch
        {
            // Best-effort writer termination before releasing lease
        }

        await BestEffortReleaseLeaseAsync(reservationId, leaseToken, findingId);
    }

    private async Task BestEffortDeleteBlobAsync(string storageKey)
    {
        try
        {
            await fileStorage.DeleteIfExistsAsync(storageKey, CancellationToken.None);
        }
        catch
        {
            // Orphan cleanup worker reconciles unreferenced blobs
        }
    }

    private async Task BestEffortReleaseLeaseAsync(Guid reservationId, Guid leaseToken, Guid findingId)
    {
        try
        {
            await leaseService.FailOrReleaseLeaseAsync(
                reservationId,
                leaseToken,
                findingId,
                UploadReservationStatus.Cancelled,
                CancellationToken.None);
        }
        catch
        {
            // Expiry quarantine worker reclaims unreferenced leases
        }
    }

    private static bool IsTransientDatabaseFault(Exception ex) =>
        ex is DbException or TimeoutException or InvalidOperationException ||
        ex.InnerException is DbException or TimeoutException;
}
