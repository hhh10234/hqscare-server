using System.Buffers.Binary;
using System.Data.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using Microsoft.Extensions.Logging;

namespace HQSCare.Application.Features.CareTasks.Commands.UploadCareTaskPhoto;

internal sealed class UploadCareTaskPhotoCommandHandler(
    ICareTaskRepository careTaskRepository,
    IMemberOrchardRepository memberOrchardRepository,
    IAttachmentRepository attachmentRepository,
    IIngressUploadConcurrencyGate concurrencyGate,
    ITaskPhotoUploadLeaseService leaseService,
    IImageValidator imageValidator,
    IFileStorage fileStorage,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    ILogger<UploadCareTaskPhotoCommandHandler> logger)
    : IRequestHandler<UploadCareTaskPhotoCommand, Result<UploadCareTaskPhotoResult>>
{
    private const int PrefixLength = 12;
    private const long MinPhotoBytes = 1024L;
    private const long MaxPhotoBytes = 10L * 1024 * 1024;
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public async Task<Result<UploadCareTaskPhotoResult>> Handle(
        UploadCareTaskPhotoCommand request,
        CancellationToken ct)
    {
        var task = await careTaskRepository.GetByIdAsync(request.TaskId, ct);
        if (task is null)
        {
            return Result.Failure<UploadCareTaskPhotoResult>(CareTaskErrors.NotFound(request.TaskId));
        }

        var orchard = await memberOrchardRepository.GetByIdAsync(task.MemberOrchardId, ct);
        if (orchard is null || !orchard.OwnerId.HasValue || orchard.OwnerId.Value != currentUser.Id)
        {
            return Result.Failure<UploadCareTaskPhotoResult>(CareTaskErrors.NotFound(request.TaskId));
        }

        var ownerId = orchard.OwnerId.Value;

        var normalizedIdemKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
            ? null
            : request.IdempotencyKey.Trim();
        if (normalizedIdemKey is { Length: > TaskPhotoUploadReservation.MaxIdempotencyKeyLength })
        {
            return Result.Failure<UploadCareTaskPhotoResult>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var gateResult = await concurrencyGate.TryEnterAsync(ct);
        if (gateResult.IsFailure)
        {
            return Result.Failure<UploadCareTaskPhotoResult>(gateResult.Error);
        }

        await using var gatePermit = gateResult.Value;

        var prefixResult = await request.FileSource.ReadPrefixAsync(PrefixLength, ct);
        if (prefixResult.IsFailure)
        {
            return Result.Failure<UploadCareTaskPhotoResult>(prefixResult.Error);
        }

        if (!HasValidImageMagicHeader(prefixResult.Value))
        {
            return Result.Failure<UploadCareTaskPhotoResult>(CareTaskErrors.PhotoAttachment.InvalidBinaryFormat);
        }

        var attemptKey = Guid.NewGuid();
        var acquireResult = await AcquireLeaseWithRecoveryAsync(task.Id, ownerId, attemptKey, normalizedIdemKey, ct);
        if (acquireResult.IsFailure)
        {
            return Result.Failure<UploadCareTaskPhotoResult>(acquireResult.Error);
        }

        var lease = acquireResult.Value;

        var bufferResult = await request.FileSource.BufferAndHashAsync(ct);
        if (bufferResult.IsFailure)
        {
            return Result.Failure<UploadCareTaskPhotoResult>(bufferResult.Error);
        }

        await using var buffered = bufferResult.Value;

        if (lease.IsReplayPending)
        {
            return await HandleIdempotentReplayAsync(task.Id, ownerId, normalizedIdemKey, buffered, ct);
        }

        if (buffered.FileSize < MinPhotoBytes ||
            buffered.FileSize > MaxPhotoBytes ||
            buffered.Content.Length != buffered.FileSize)
        {
            return Result.Failure<UploadCareTaskPhotoResult>(CareTaskErrors.PhotoAttachment.InvalidBinaryFormat);
        }

        var reconcileResult = await leaseService.ReconcileActualSizeAsync(
            lease.ReservationId,
            lease.LeaseToken,
            buffered.FileSize,
            buffered.Sha256Hex,
            ct);
        if (reconcileResult.IsFailure)
        {
            return Result.Failure<UploadCareTaskPhotoResult>(reconcileResult.Error);
        }

        buffered.Content.Position = 0;
        var validationResult = await imageValidator.ValidateAsync(buffered.Content, buffered.ContentType, ct);
        if (validationResult.IsFailure)
        {
            return Result.Failure<UploadCareTaskPhotoResult>(validationResult.Error);
        }

        var validated = validationResult.Value;
        var safeFileName = NormalizeFileName(buffered.FileName);

        try
        {
            buffered.Content.Position = 0;
            await fileStorage.UploadAsync(buffered.Content, lease.StorageKey, validated.MimeType, ct);
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or HttpRequestException ||
                                   ex.InnerException is IOException or TimeoutException or HttpRequestException)
        {
            if (logger.IsEnabled(LogLevel.Error))
            {
                logger.LogError(ex, "Blob storage upload failed for Task {TaskId}, Attempt {AttemptKey}.", task.Id, lease.AttemptKey);
            }

            return Result.Failure<UploadCareTaskPhotoResult>(StorageErrors.BlobUnavailable);
        }

        var finalizeResult = await FinalizeWithRecoveryAsync(
            lease.ReservationId,
            lease.LeaseToken,
            task.Id,
            ownerId,
            lease.AttemptKey,
            buffered.Sha256Hex,
            buffered.FileSize,
            safeFileName,
            validated.MimeType,
            ct);
        if (finalizeResult.IsFailure)
        {
            return Result.Failure<UploadCareTaskPhotoResult>(finalizeResult.Error);
        }

        var finalized = finalizeResult.Value;
        var dto = new AttachmentDto(
            finalized.AttachmentId,
            task.Id,
            safeFileName,
            finalized.FileSize,
            validated.MimeType,
            validated.Width,
            validated.Height,
            timeProvider.GetUtcNow());

        return Result.Success(new UploadCareTaskPhotoResult(dto, IsIdempotentReplay: false));
    }

    private async Task<Result<UploadLeaseResult>> AcquireLeaseWithRecoveryAsync(
        Guid taskId,
        Guid ownerId,
        Guid attemptKey,
        string? normalizedIdemKey,
        CancellationToken ct)
    {
        try
        {
            return await leaseService.AcquireLeaseAsync(
                taskId,
                ownerId,
                attemptKey,
                normalizedIdemKey,
                MaxPhotoBytes,
                ct);
        }
        catch (Exception ex) when (ex is DbException or TimeoutException ||
                                   ex.InnerException is DbException or TimeoutException)
        {
            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning(ex, "Transient database failure acquiring upload lease for Task {TaskId}; resolving attempt.", taskId);
            }

            var resolveResult = await leaseService.ResolveUploadAttemptAsync(
                taskId,
                ownerId,
                attemptKey,
                normalizedIdemKey,
                ct);
            if (resolveResult.IsFailure)
            {
                return Result.Failure<UploadLeaseResult>(resolveResult.Error);
            }

            var resolution = resolveResult.Value;
            if (resolution.Found &&
                resolution.ReservationId.HasValue &&
                resolution.LeaseToken.HasValue &&
                resolution.Status is UploadReservationStatus.Committed or UploadReservationStatus.Referenced &&
                normalizedIdemKey is not null)
            {
                return Result.Success(new UploadLeaseResult(
                    resolution.ReservationId.Value,
                    resolution.LeaseToken.Value,
                    attemptKey,
                    string.Empty,
                    IsReplayPending: true,
                    timeProvider.GetUtcNow().AddMinutes(30)));
            }

            return Result.Failure<UploadLeaseResult>(StorageErrors.DatabaseUnavailable);
        }
    }

    private async Task<Result<FinalizeUploadResult>> FinalizeWithRecoveryAsync(
        Guid reservationId,
        Guid leaseToken,
        Guid taskId,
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
                taskId,
                ownerId,
                attemptKey,
                sha256Hex,
                fileSize,
                fileName,
                contentType,
                ct);
        }
        catch (Exception ex) when (ex is DbException or TimeoutException ||
                                   ex.InnerException is DbException or TimeoutException)
        {
            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning(ex, "Transient database failure finalizing upload for Task {TaskId}; resolving commit outcome.", taskId);
            }

            return await leaseService.ResolveOrRetryFinalizeAsync(
                reservationId,
                leaseToken,
                taskId,
                ownerId,
                attemptKey,
                sha256Hex,
                fileSize,
                fileName,
                contentType,
                ct);
        }
    }

    private async Task<Result<UploadCareTaskPhotoResult>> HandleIdempotentReplayAsync(
        Guid taskId,
        Guid ownerId,
        string? normalizedIdemKey,
        BufferedPhotoStream buffered,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(normalizedIdemKey))
        {
            return Result.Failure<UploadCareTaskPhotoResult>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var verifyResult = await leaseService.VerifyIdempotentReplayAsync(
            taskId,
            ownerId,
            normalizedIdemKey,
            buffered.Sha256Hex,
            ct);
        if (verifyResult.IsFailure)
        {
            return Result.Failure<UploadCareTaskPhotoResult>(verifyResult.Error);
        }

        var existing = await attachmentRepository.GetByIdAndTaskIdAsync(verifyResult.Value, taskId, ct);
        if (existing is null)
        {
            return Result.Failure<UploadCareTaskPhotoResult>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var (width, height) = TryReadImageDimensionsFromHeader(buffered.Content, existing.ContentType);
        var dto = new AttachmentDto(
            existing.Id,
            taskId,
            existing.FileName,
            existing.FileSize,
            existing.ContentType,
            width,
            height,
            existing.UploadedAt);

        return Result.Success(new UploadCareTaskPhotoResult(dto, IsIdempotentReplay: true));
    }

    private static string NormalizeFileName(string rawFileName)
    {
        var name = Path.GetFileName(string.IsNullOrWhiteSpace(rawFileName) ? "photo.bin" : rawFileName.Trim());
        if (string.IsNullOrWhiteSpace(name))
        {
            name = "photo.bin";
        }

        return name.Length > Attachment.MaxFileNameLength
            ? name[..Attachment.MaxFileNameLength]
            : name;
    }

    private static bool HasValidImageMagicHeader(byte[] prefix)
    {
        if (prefix is null || prefix.Length < PrefixLength)
        {
            return false;
        }

        // JPEG: FF D8 FF
        if (prefix[0] == 0xFF && prefix[1] == 0xD8 && prefix[2] == 0xFF)
        {
            return true;
        }

        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (prefix.AsSpan(0, PngSignature.Length).SequenceEqual(PngSignature))
        {
            return true;
        }

        // WebP: RIFF....WEBP
        if (prefix[0] == (byte)'R' && prefix[1] == (byte)'I' && prefix[2] == (byte)'F' && prefix[3] == (byte)'F' &&
            prefix[8] == (byte)'W' && prefix[9] == (byte)'E' && prefix[10] == (byte)'B' && prefix[11] == (byte)'P')
        {
            return true;
        }

        return false;
    }

    private static (int Width, int Height) TryReadImageDimensionsFromHeader(MemoryStream content, string contentType)
    {
        var originalPos = content.Position;
        try
        {
            content.Position = 0;
            if (!content.TryGetBuffer(out var segment) || segment.Count < 12)
            {
                return (0, 0);
            }

            var data = segment.AsSpan();
            return contentType switch
            {
                "image/png" => TryReadPngDimensions(data),
                "image/jpeg" => TryReadJpegDimensions(data),
                "image/webp" => TryReadWebpDimensions(data),
                _ => (0, 0)
            };
        }
        catch
        {
            return (0, 0);
        }
        finally
        {
            content.Position = originalPos;
        }
    }

    private static (int Width, int Height) TryReadPngDimensions(ReadOnlySpan<byte> data)
    {
        if (data.Length < 24 || !data[..8].SequenceEqual(PngSignature))
        {
            return (0, 0);
        }

        if (data[12] != (byte)'I' || data[13] != (byte)'H' || data[14] != (byte)'D' || data[15] != (byte)'R')
        {
            return (0, 0);
        }

        var width = BinaryPrimitives.ReadInt32BigEndian(data.Slice(16, 4));
        var height = BinaryPrimitives.ReadInt32BigEndian(data.Slice(20, 4));
        return width > 0 && height > 0 ? (width, height) : (0, 0);
    }

    private static (int Width, int Height) TryReadJpegDimensions(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8)
        {
            return (0, 0);
        }

        var index = 2;
        while (index + 3 < data.Length)
        {
            if (data[index] != 0xFF)
            {
                index++;
                continue;
            }

            while (index < data.Length && data[index] == 0xFF)
            {
                index++;
            }

            if (index >= data.Length)
            {
                break;
            }

            var marker = data[index++];
            if (marker is 0xD8 or 0xD9 or (>= 0xD0 and <= 0xD7) or 0x01)
            {
                continue;
            }

            if (index + 1 >= data.Length)
            {
                break;
            }

            var segmentLength = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(index, 2));
            if (segmentLength < 2 || index + segmentLength > data.Length)
            {
                break;
            }

            if (marker is 0xC0 or 0xC1 or 0xC2 or 0xC3 && segmentLength >= 7)
            {
                var height = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(index + 3, 2));
                var width = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(index + 5, 2));
                return width > 0 && height > 0 ? (width, height) : (0, 0);
            }

            index += segmentLength;
        }

        return (0, 0);
    }

    private static (int Width, int Height) TryReadWebpDimensions(ReadOnlySpan<byte> data)
    {
        if (data.Length < 30 ||
            data[0] != (byte)'R' || data[1] != (byte)'I' || data[2] != (byte)'F' || data[3] != (byte)'F' ||
            data[8] != (byte)'W' || data[9] != (byte)'E' || data[10] != (byte)'B' || data[11] != (byte)'P')
        {
            return (0, 0);
        }

        var chunk = data.Slice(12, 4);
        if (chunk[0] == (byte)'V' && chunk[1] == (byte)'P' && chunk[2] == (byte)'8' && chunk[3] == (byte)'X')
        {
            var width = 1 + (data[24] | (data[25] << 8) | (data[26] << 16));
            var height = 1 + (data[27] | (data[28] << 8) | (data[29] << 16));
            return (width, height);
        }

        if (chunk[0] == (byte)'V' && chunk[1] == (byte)'P' && chunk[2] == (byte)'8' && chunk[3] == (byte)'L' && data[20] == 0x2F)
        {
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(21, 4));
            var width = (int)(bits & 0x3FFF) + 1;
            var height = (int)((bits >> 14) & 0x3FFF) + 1;
            return (width, height);
        }

        if (chunk[0] == (byte)'V' && chunk[1] == (byte)'P' && chunk[2] == (byte)'8' && chunk[3] == (byte)' ')
        {
            var width = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(26, 2)) & 0x3FFF;
            var height = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(28, 2)) & 0x3FFF;
            return width > 0 && height > 0 ? (width, height) : (0, 0);
        }

        return (0, 0);
    }
}
