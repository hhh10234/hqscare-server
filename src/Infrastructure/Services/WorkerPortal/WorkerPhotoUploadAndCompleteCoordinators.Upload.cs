using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.WorkerPortal;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed partial class WorkerPhotoUploadAndCompleteCoordinators
{
    private PhotoStorageOptions Options => photoStorageOptions.Value;

    public async Task<Result<WorkerUploadLeaseOutcome>> AcquireWorkerUploadLeaseAsync(
        WorkerUploadLeaseRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.TaskId == Guid.Empty
            || request.WorkerId == Guid.Empty
            || request.WorkerSessionId == Guid.Empty
            || request.InvitationGeneration <= 0
            || request.AttemptKey == Guid.Empty)
        {
            return Result.Failure<WorkerUploadLeaseOutcome>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var normalizedIdemKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
            ? null
            : request.IdempotencyKey.Trim();
        if (normalizedIdemKey is { Length: > TaskPhotoUploadReservation.MaxIdempotencyKeyLength })
        {
            return Result.Failure<WorkerUploadLeaseOutcome>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var reservedBytes = request.ReservedBytes > 0 ? request.ReservedBytes : Options.WorstCaseReservationBytes;
        if (reservedBytes > Options.WorstCaseReservationBytes)
        {
            return Result.Failure<WorkerUploadLeaseOutcome>(CareTaskErrors.PhotoAttachment.StagingQuotaExceeded);
        }

        context.ChangeTracker.Clear();

        try
        {
            var coordResult = await lockCoordinator.ExecuteAsync(
                [
                    new WorkerPortalLockRequest(WorkerPortalLockResourceKind.GlobalStorageVolumeAccounting, Guid.Empty),
                    new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskPhotoUpload, request.TaskId),
                    new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, request.TaskId),
                ],
                async innerCt =>
                {
                    var now = timeProvider.GetUtcNow();
                    var authResult = await ValidateActiveWorkerSessionAsync(
                        request.TaskId,
                        request.WorkerId,
                        request.WorkerSessionId,
                        request.InvitationGeneration,
                        requireOpenTask: true,
                        requireInProgressOnly: false,
                        now,
                        innerCt);
                    if (authResult.IsFailure)
                    {
                        return Result.Failure<WorkerUploadLeaseOutcome>(authResult.Error);
                    }

                    if (normalizedIdemKey is not null)
                    {
                        var existing = await context.TaskPhotoUploadReservations
                            .AsNoTracking()
                            .FirstOrDefaultAsync(
                                r => r.TaskId == request.TaskId
                                    && r.ActorType == ActorType.WorkerToken
                                    && r.WorkerSessionId == request.WorkerSessionId
                                    && r.InvitationGeneration == request.InvitationGeneration
                                    && r.IdempotencyKey == normalizedIdemKey,
                                innerCt);

                        if (existing is not null)
                        {
                            if (existing.Status is UploadReservationStatus.Reserved or UploadReservationStatus.Uploaded)
                            {
                                return existing.ExpiresAt <= now
                                    ? Result.Failure<WorkerUploadLeaseOutcome>(CareTaskErrors.PhotoAttachment.LeaseExpired)
                                    : Result.Failure<WorkerUploadLeaseOutcome>(CareTaskErrors.PhotoAttachment.UploadInProgress);
                            }

                            if (existing.Status is UploadReservationStatus.Committed or UploadReservationStatus.Referenced)
                            {
                                if (existing.ExpiresAt <= now || !existing.AttachmentId.HasValue)
                                {
                                    return Result.Failure<WorkerUploadLeaseOutcome>(CareTaskErrors.PhotoAttachment.LeaseExpired);
                                }

                                var existingAttachment = await context.Attachments
                                    .AsNoTracking()
                                    .SingleOrDefaultAsync(a => a.Id == existing.AttachmentId.Value, innerCt);
                                if (existingAttachment is null)
                                {
                                    return Result.Failure<WorkerUploadLeaseOutcome>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
                                }

                                var existingDto = new WorkerAttachmentResponse(
                                    existingAttachment.Id,
                                    request.TaskId,
                                    existingAttachment.FileName,
                                    existingAttachment.FileSize,
                                    existingAttachment.ContentType,
                                    Width: 0,
                                    Height: 0,
                                    existingAttachment.UploadedAt,
                                    $"/api/worker-portal/tasks/{request.TaskId}/photos/{existingAttachment.Id}");

                                return Result.Success(new WorkerUploadLeaseOutcome(
                                    existing.Id,
                                    existing.LeaseToken,
                                    existing.AttemptKey,
                                    existing.StorageKey,
                                    IsCommittedReplay: true,
                                    ExistingAttachmentId: existing.AttachmentId,
                                    ExistingSha256Hex: existing.PayloadHash,
                                    ExpiresAt: existing.ExpiresAt,
                                    ExistingAttachment: existingDto));
                            }

                            return Result.Failure<WorkerUploadLeaseOutcome>(CareTaskErrors.PhotoAttachment.LeaseExpired);
                        }
                    }

                    var accounting = await context.StorageVolumeAccountings
                        .SingleOrDefaultAsync(x => x.Id == StorageVolumeAccounting.SingletonId, innerCt);
                    // Gate 1 (503): Physical telemetry freshness and hard ceiling.
                    if (!PhotoUploadCapacity.HasUsablePhysicalTelemetry(accounting, now, Options))
                    {
                        return Result.Failure<WorkerUploadLeaseOutcome>(StorageErrors.CapacityUnknownOrExceeded);
                    }

                    // Gate 2 (400): Per-task unreferenced staging quota (15 slots / 150 MiB).
                    var activeStaging = await context.TaskPhotoUploadReservations
                        .AsNoTracking()
                        .Where(r => r.TaskId == request.TaskId
                            && r.Status != UploadReservationStatus.Referenced
                            && r.Status != UploadReservationStatus.Purged)
                        .GroupBy(_ => 1)
                        .Select(g => new { Count = g.Count(), TotalBytes = g.Sum(r => r.ReservedBytes) })
                        .FirstOrDefaultAsync(innerCt);

                    if ((activeStaging?.Count ?? 0) + 1 > Options.MaxStagingSlotsPerTask
                        || (activeStaging?.TotalBytes ?? 0L) + reservedBytes > Options.MaxStagingBytesPerTask)
                    {
                        return Result.Failure<WorkerUploadLeaseOutcome>(CareTaskErrors.PhotoAttachment.StagingQuotaExceeded);
                    }

                    // Gate 3 (507): Global logical volume ceiling.
                    if (PhotoUploadCapacity.GetLogicalCapacityError(accounting, reservedBytes, Options) is { } logicalError)
                    {
                        return Result.Failure<WorkerUploadLeaseOutcome>(logicalError);
                    }

                    // Gate 4 (429): UTC daily ingestion ceiling.
                    var utcToday = DateOnly.FromDateTime(now.UtcDateTime);
                    var dailyLedger = await context.DailyStorageIngestionLedgers
                        .SingleOrDefaultAsync(d => d.DateUtc == utcToday, innerCt);

                    if (!PhotoUploadCapacity.CanChargeDailyIngestion(dailyLedger, reservedBytes, Options))
                    {
                        return Result.Failure<WorkerUploadLeaseOutcome>(StorageErrors.DailyIngestionCeilingExceeded);
                    }

                    var leaseToken = Guid.NewGuid();
                    var storageKey = $"care-tasks/{request.TaskId:N}/{request.AttemptKey:N}/{Guid.NewGuid():N}.bin";
                    var expiresAt = now.Add(Options.LeaseTtl);

                    var reservation = TaskPhotoUploadReservation.CreateReserved(
                        request.TaskId,
                        request.WorkerId,
                        normalizedIdemKey,
                        storageKey,
                        reservedBytes,
                        request.AttemptKey,
                        leaseToken,
                        now,
                        expiresAt,
                        ActorType.WorkerToken,
                        request.WorkerSessionId,
                        request.InvitationGeneration);

                    await context.TaskPhotoUploadReservations.AddAsync(reservation, innerCt);

                    if (dailyLedger is null)
                    {
                        dailyLedger = DailyStorageIngestionLedger.Create(utcToday, reservedBytes, Options.MaxDailyIngestionBytes);
                        await context.DailyStorageIngestionLedgers.AddAsync(dailyLedger, innerCt);
                    }
                    else
                    {
                        dailyLedger.RecordIngestion(reservedBytes);
                    }

                    accounting.ReserveWriterLiability(reservedBytes);

                    await context.SaveChangesAsync(innerCt);

                    return Result.Success(new WorkerUploadLeaseOutcome(
                        reservation.Id,
                        leaseToken,
                        request.AttemptKey,
                        storageKey,
                        IsCommittedReplay: false,
                        ExistingAttachmentId: null,
                        ExistingSha256Hex: null,
                        ExpiresAt: expiresAt,
                        ExistingAttachment: null));
                },
                ct);

            return coordResult;
        }
        catch (Exception ex) when (IsDatabaseException(ex))
        {
            return Result.Failure<WorkerUploadLeaseOutcome>(StorageErrors.DatabaseUnavailable);
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }

    public async Task<Result<WorkerPhotoFinalizeOutcome>> FinalizeWorkerUploadAsync(
        WorkerPhotoFinalizeRequest request,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.ReservationId == Guid.Empty
            || request.LeaseToken == Guid.Empty
            || request.TaskId == Guid.Empty
            || request.WorkerId == Guid.Empty
            || request.WorkerSessionId == Guid.Empty
            || request.InvitationGeneration <= 0
            || request.FileSize <= 0
            || string.IsNullOrWhiteSpace(request.StorageKey)
            || string.IsNullOrWhiteSpace(request.FileName)
            || string.IsNullOrWhiteSpace(request.ContentType)
            || string.IsNullOrWhiteSpace(request.Sha256Hex))
        {
            return Result.Failure<WorkerPhotoFinalizeOutcome>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        context.ChangeTracker.Clear();

        try
        {
            var coordResult = await lockCoordinator.ExecuteAsync(
                [
                    new WorkerPortalLockRequest(WorkerPortalLockResourceKind.GlobalStorageVolumeAccounting, Guid.Empty),
                    new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskPhotoUpload, request.TaskId),
                    new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, request.TaskId),
                ],
                async innerCt =>
                {
                    var now = timeProvider.GetUtcNow();
                    var authResult = await ValidateActiveWorkerSessionAsync(
                        request.TaskId,
                        request.WorkerId,
                        request.WorkerSessionId,
                        request.InvitationGeneration,
                        requireOpenTask: true,
                        requireInProgressOnly: false,
                        now,
                        innerCt);
                    if (authResult.IsFailure)
                    {
                        return Result.Failure<WorkerPhotoFinalizeOutcome>(authResult.Error);
                    }

                    var reservation = await context.TaskPhotoUploadReservations
                        .SingleOrDefaultAsync(r => r.Id == request.ReservationId, innerCt);
                    if (reservation is null
                        || reservation.TaskId != request.TaskId
                        || reservation.LeaseToken != request.LeaseToken
                        || reservation.ActorType != ActorType.WorkerToken
                        || reservation.WorkerSessionId != request.WorkerSessionId
                        || reservation.InvitationGeneration != request.InvitationGeneration)
                    {
                        return Result.Failure<WorkerPhotoFinalizeOutcome>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
                    }

                    if (reservation.PurgeClaimedAt.HasValue
                        || reservation.Status is UploadReservationStatus.Purged or UploadReservationStatus.Cancelled)
                    {
                        return Result.Failure<WorkerPhotoFinalizeOutcome>(CareTaskErrors.PhotoAttachment.LeaseFencedOut);
                    }

                    if (reservation.Status == UploadReservationStatus.Expired || reservation.ExpiresAt <= now)
                    {
                        return Result.Failure<WorkerPhotoFinalizeOutcome>(CareTaskErrors.PhotoAttachment.LeaseExpired);
                    }

                    var normalizedHash = request.Sha256Hex.Trim();
                    if (reservation.Status is UploadReservationStatus.Committed or UploadReservationStatus.Referenced)
                    {
                        if (!string.Equals(reservation.PayloadHash, normalizedHash, StringComparison.OrdinalIgnoreCase))
                        {
                            return Result.Failure<WorkerPhotoFinalizeOutcome>(CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch);
                        }

                        if (!reservation.AttachmentId.HasValue)
                        {
                            return Result.Failure<WorkerPhotoFinalizeOutcome>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
                        }

                        var existingAtt = await context.Attachments
                            .AsNoTracking()
                            .SingleOrDefaultAsync(a => a.Id == reservation.AttachmentId.Value, innerCt);
                        if (existingAtt is null)
                        {
                            return Result.Failure<WorkerPhotoFinalizeOutcome>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
                        }

                        var replayUrl = string.IsNullOrWhiteSpace(request.DownloadUrl)
                            ? $"/api/worker-portal/tasks/{request.TaskId}/photos/{existingAtt.Id}"
                            : request.DownloadUrl;

                        return Result.Success(new WorkerPhotoFinalizeOutcome(
                            new WorkerAttachmentResponse(
                                existingAtt.Id,
                                request.TaskId,
                                existingAtt.FileName,
                                existingAtt.FileSize,
                                existingAtt.ContentType,
                                request.Width,
                                request.Height,
                                existingAtt.UploadedAt,
                                replayUrl),
                            IsIdempotentReplay: true));
                    }

                    if (reservation.ChargeState != ChargeAccountingState.Outstanding)
                    {
                        return Result.Failure<WorkerPhotoFinalizeOutcome>(CareTaskErrors.PhotoAttachment.LeaseFencedOut);
                    }

                    var attachment = Attachment.Create(
                        "CareTask",
                        request.TaskId,
                        FileType.Photo,
                        DocumentKind.CompletionPhoto,
                        request.StorageKey,
                        request.FileName,
                        request.ContentType,
                        request.FileSize,
                        uploadedBy: null,
                        actorType: ActorType.WorkerToken,
                        uploadedAt: now);

                    await context.Attachments.AddAsync(attachment, innerCt);

                    var binding = WorkerPhotoBinding.Create(
                        attachment.Id,
                        request.TaskId,
                        request.WorkerId,
                        request.WorkerSessionId,
                        request.InvitationGeneration,
                        now);

                    await context.WorkerPhotoBindings.AddAsync(binding, innerCt);

                    reservation.MarkCommitted(attachment.Id, normalizedHash, request.FileSize);

                    var accounting = await context.StorageVolumeAccountings
                        .SingleOrDefaultAsync(a => a.Id == StorageVolumeAccounting.SingletonId, innerCt);
                    if (accounting is null)
                    {
                        return Result.Failure<WorkerPhotoFinalizeOutcome>(StorageErrors.CapacityUnknownOrExceeded);
                    }

                    accounting.ReconcileToAllocated(reservation.ReservedBytes, request.FileSize);

                    await context.SaveChangesAsync(innerCt);

                    var downloadUrl = string.IsNullOrWhiteSpace(request.DownloadUrl)
                        ? $"/api/worker-portal/tasks/{request.TaskId}/photos/{attachment.Id}"
                        : request.DownloadUrl;

                    var dto = new WorkerAttachmentResponse(
                        attachment.Id,
                        request.TaskId,
                        attachment.FileName,
                        attachment.FileSize,
                        attachment.ContentType,
                        request.Width,
                        request.Height,
                        now,
                        downloadUrl);

                    return Result.Success(new WorkerPhotoFinalizeOutcome(dto, IsIdempotentReplay: false));
                },
                ct);

            return coordResult;
        }
        catch (Exception ex) when (IsDatabaseException(ex))
        {
            return Result.Failure<WorkerPhotoFinalizeOutcome>(StorageErrors.CommitAmbiguous);
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }

    public async Task<Result> AbortOrFenceWorkerUploadAsync(
        Guid reservationId,
        Guid leaseToken,
        CancellationToken ct = default)
    {
        if (reservationId == Guid.Empty || leaseToken == Guid.Empty)
        {
            return Result.Success();
        }

        context.ChangeTracker.Clear();

        var taskId = await context.TaskPhotoUploadReservations
            .AsNoTracking()
            .Where(r => r.Id == reservationId && r.LeaseToken == leaseToken)
            .Select(r => r.TaskId)
            .FirstOrDefaultAsync(ct);

        if (taskId == Guid.Empty)
        {
            return Result.Success();
        }

        try
        {
            var coordResult = await lockCoordinator.ExecuteAsync<bool>(
                [
                    new WorkerPortalLockRequest(WorkerPortalLockResourceKind.GlobalStorageVolumeAccounting, Guid.Empty),
                    new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskPhotoUpload, taskId),
                ],
                async innerCt =>
                {
                    var reservation = await context.TaskPhotoUploadReservations
                        .SingleOrDefaultAsync(r => r.Id == reservationId && r.LeaseToken == leaseToken, innerCt);

                    if (reservation is null
                        || reservation.PurgeClaimedAt.HasValue
                        || reservation.Status is not (UploadReservationStatus.Reserved or UploadReservationStatus.Uploaded))
                    {
                        return Result.Success(true);
                    }

                    reservation.CancelOrExpire(
                        UploadReservationStatus.Cancelled,
                        reservation.ChargeState,
                        requiresManualReconciliation: true);

                    await context.SaveChangesAsync(innerCt);
                    return Result.Success(true);
                },
                ct);

            return coordResult.IsFailure ? Result.Failure(coordResult.Error) : Result.Success();
        }
        catch (Exception ex) when (IsDatabaseException(ex))
        {
            return Result.Failure(StorageErrors.DatabaseUnavailable);
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }
}
