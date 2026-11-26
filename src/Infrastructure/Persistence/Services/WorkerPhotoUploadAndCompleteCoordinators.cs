using System.Data.Common;
using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Application.Features.WorkerPortal.Projection;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;
using HQSCare.Infrastructure.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Persistence.Services;

/// <summary>
/// Implements Slice 57C SQL coordinators and private photo read authorization through
/// <see cref="WorkerPortalLockCoordinator"/> (ensuring canonical sp_getapplock ordering, clean rollback,
/// zero SQL locks/transactions held across physical blob I/O, and inline completion projection publication).
/// </summary>
internal sealed class WorkerPhotoUploadAndCompleteCoordinators(
    ApplicationDbContext context,
    WorkerPortalLockCoordinator lockCoordinator,
    TimeProvider timeProvider,
    IOptions<PhotoStorageOptions> photoStorageOptions,
    IClientIpProvider clientIpProvider)
    : IWorkerPhotoUploadCoordinator,
      IWorkerTaskCompletionCoordinator,
      IWorkerPhotoReadAuthorizer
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

                                var existingDto = new WorkerAttachmentDto(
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
                    if (accounting is null)
                    {
                        return Result.Failure<WorkerUploadLeaseOutcome>(StorageErrors.CapacityUnknownOrExceeded);
                    }

                    // Gate 1 (503): Physical telemetry freshness and hard ceiling.
                    if (!accounting.LastObservedMetricTimestamp.HasValue
                        || !accounting.LastPhysicalBytesObserved.HasValue
                        || (now - accounting.LastObservedMetricTimestamp.Value) > Options.TelemetryStalenessTolerance
                        || accounting.LastPhysicalBytesObserved.Value >= Options.MaxPhysicalThresholdBytes)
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
                    var effectiveMaxLogical = Math.Min(accounting.MaxVolumeBytes, Options.MaxLogicalVolumeBytes);
                    if (accounting.TotalAllocatedBytes + accounting.OutstandingWriterLiabilityBytes + reservedBytes > effectiveMaxLogical)
                    {
                        return Result.Failure<WorkerUploadLeaseOutcome>(new StorageLogicalCapacityExceededError(
                            accounting.TotalAllocatedBytes,
                            accounting.OutstandingWriterLiabilityBytes,
                            reservedBytes,
                            effectiveMaxLogical));
                    }

                    // Gate 4 (429): UTC daily ingestion ceiling.
                    var utcToday = DateOnly.FromDateTime(now.UtcDateTime);
                    var dailyLedger = await context.DailyStorageIngestionLedgers
                        .SingleOrDefaultAsync(d => d.DateUtc == utcToday, innerCt);

                    var currentDailyBytes = dailyLedger?.IngestedBytes ?? 0L;
                    var dailyLimit = dailyLedger?.MaxDailyIngestionBytes ?? Options.MaxDailyIngestionBytes;
                    if (currentDailyBytes + reservedBytes > dailyLimit)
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
                            new WorkerAttachmentDto(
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

                    var dto = new WorkerAttachmentDto(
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

    public async Task<Result<IReadOnlyList<WorkerPhotoClaimCandidate>>> PreflightQueryCandidatePhotosAsync(
        WorkerTaskActorContext actor,
        IReadOnlyList<Guid> photoAttachmentIds,
        byte[] expectedRowVersion,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(photoAttachmentIds);
        ArgumentNullException.ThrowIfNull(expectedRowVersion);

        context.ChangeTracker.Clear();

        try
        {
            return await lockCoordinator.ExecuteAsync(
                [
                    new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskPhotoUpload, actor.TaskId),
                    new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, actor.TaskId),
                ],
                async innerCt =>
                {
                    var now = timeProvider.GetUtcNow();
                    var validation = await ValidateCompleteCandidatesAsync(
                        actor,
                        photoAttachmentIds,
                        expectedRowVersion,
                        trackTaskForUpdate: false,
                        now,
                        innerCt);
                    if (validation.IsFailure)
                    {
                        return Result.Failure<IReadOnlyList<WorkerPhotoClaimCandidate>>(validation.Error);
                    }

                    var candidates = validation.Value.OrderedAttachments
                        .Select(a => new WorkerPhotoClaimCandidate(
                            a.Id,
                            a.FileUrl,
                            a.FileName,
                            a.ContentType,
                            a.FileSize,
                            a.UploadedAt))
                        .ToArray();

                    return Result.Success<IReadOnlyList<WorkerPhotoClaimCandidate>>(candidates);
                },
                ct);
        }
        catch (Exception ex) when (IsDatabaseException(ex))
        {
            return Result.Failure<IReadOnlyList<WorkerPhotoClaimCandidate>>(WorkerPortalErrors.SecurityStateUnavailable);
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }

    public async Task<Result<WorkerCompleteTaskResponseDto>> ExecuteAtomicCompletionAsync(
        WorkerTaskActorContext actor,
        IReadOnlyList<Guid> photoAttachmentIds,
        string? normalizedCompletionNotes,
        byte[] expectedRowVersion,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(photoAttachmentIds);
        ArgumentNullException.ThrowIfNull(expectedRowVersion);

        context.ChangeTracker.Clear();

        try
        {
            return await lockCoordinator.ExecuteAsync(
                [
                    new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskPhotoUpload, actor.TaskId),
                    new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, actor.TaskId),
                ],
                async innerCt =>
                {
                    var now = timeProvider.GetUtcNow();
                    var validation = await ValidateCompleteCandidatesAsync(
                        actor,
                        photoAttachmentIds,
                        expectedRowVersion,
                        trackTaskForUpdate: true,
                        now,
                        innerCt);
                    if (validation.IsFailure)
                    {
                        return Result.Failure<WorkerCompleteTaskResponseDto>(validation.Error);
                    }

                    var (task, securityState, _, reservations) = validation.Value;

                    foreach (var reservation in reservations)
                    {
                        reservation.MarkReferenced(now);
                    }

                    var reportResult = task.ReportCompletion(
                        now,
                        photoAttachmentIds,
                        normalizedCompletionNotes,
                        actor.WorkerId);
                    if (reportResult.IsFailure)
                    {
                        return Result.Failure<WorkerCompleteTaskResponseDto>(reportResult.Error);
                    }

                    securityState.CloseGeneration(now);

                    var sessionsToRevoke = await context.WorkerPortalSessions
                        .Where(s => s.CareTaskId == actor.TaskId
                            && s.InvitationGeneration == actor.Generation
                            && (s.State == WorkerSessionState.Active || s.State == WorkerSessionState.Consumed))
                        .ToListAsync(innerCt);

                    foreach (var session in sessionsToRevoke)
                    {
                        if (session.State == WorkerSessionState.Active)
                        {
                            session.Revoke(now, "TaskCompleted");
                        }
                    }

                    var openRejoins = await context.WorkerRejoinRequests
                        .Where(r => r.CareTaskId == actor.TaskId
                            && r.InvitationGeneration == actor.Generation
                            && (r.State == WorkerRejoinRequestState.Pending || r.State == WorkerRejoinRequestState.Approved))
                        .ToListAsync(innerCt);

                    foreach (var rejoin in openRejoins)
                    {
                        rejoin.Invalidate(now);
                    }

                    var openAdmissionHolds = await context.WorkerRejoinAdmissionReservations
                        .Where(r => r.CareTaskId == actor.TaskId
                            && r.InvitationGeneration == actor.Generation
                            && r.State == WorkerReservationState.Reserved)
                        .ToListAsync(innerCt);

                    foreach (var hold in openAdmissionHolds)
                    {
                        hold.Invalidate();
                    }

                    var projResult = await PublishInlineCompletionProjectionAsync(
                        task,
                        actor.SessionId,
                        now,
                        innerCt);
                    if (projResult.IsFailure)
                    {
                        return Result.Failure<WorkerCompleteTaskResponseDto>(projResult.Error);
                    }

                    var newValuesJson = JsonSerializer.Serialize(new
                    {
                        Status = CareTaskStatus.Completed.ToString(),
                        CompletedByWorkerId = actor.WorkerId,
                        CompletedAt = now,
                        PhotoCount = photoAttachmentIds.Count
                    });

                    await context.ChangeHistories.AddAsync(
                        ChangeHistory.Create(
                            entityType: "CareTask",
                            entityId: task.Id,
                            action: "StatusChange",
                            changedFields: "[\"Status\",\"CompletedAt\",\"CompletionPayload\"]",
                            oldValues: "{\"Status\":\"InProgress\"}",
                            newValues: newValuesJson,
                            reason: null,
                            changedBy: null,
                            actorType: ActorType.WorkerToken,
                            changedAt: now,
                            clientIp: clientIpProvider.ClientIp),
                        innerCt);

                    try
                    {
                        await context.SaveChangesAsync(innerCt);
                    }
                    catch (DbUpdateConcurrencyException)
                    {
                        return Result.Failure<WorkerCompleteTaskResponseDto>(CommonErrors.ConcurrencyConflict);
                    }

                    return Result.Success(new WorkerCompleteTaskResponseDto(
                        task.Id,
                        task.Status.ToString(),
                        task.StartedAt,
                        task.CompletedAt,
                        Convert.ToBase64String(task.RowVersion)));
                },
                ct);
        }
        catch (Exception ex) when (IsDatabaseException(ex))
        {
            return Result.Failure<WorkerCompleteTaskResponseDto>(WorkerPortalErrors.CommitAmbiguous);
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }

    public async Task<Result<WorkerAuthorizedPhotoTarget>> AuthorizePrivatePhotoReadAsync(
        WorkerTaskActorContext actor,
        Guid photoId,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(actor);

        if (photoId == Guid.Empty)
        {
            return Result.Failure<WorkerAuthorizedPhotoTarget>(CareTaskErrors.NotFound(actor.TaskId));
        }

        context.ChangeTracker.Clear();

        try
        {
            return await lockCoordinator.ExecuteAsync(
                [
                    new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskPhotoUpload, actor.TaskId),
                    new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, actor.TaskId),
                ],
                async innerCt =>
                {
                    var now = timeProvider.GetUtcNow();
                    var authResult = await ValidateActiveWorkerSessionAsync(
                        actor.TaskId,
                        actor.WorkerId,
                        actor.SessionId,
                        actor.Generation,
                        requireOpenTask: false,
                        requireInProgressOnly: false,
                        now,
                        innerCt);
                    if (authResult.IsFailure)
                    {
                        return Result.Failure<WorkerAuthorizedPhotoTarget>(authResult.Error);
                    }

                    var task = authResult.Value.Task;

                    var attachment = await context.Attachments
                        .AsNoTracking()
                        .SingleOrDefaultAsync(a => a.Id == photoId, innerCt);
                    if (attachment is null
                        || !string.Equals(attachment.EntityType, "CareTask", StringComparison.Ordinal)
                        || attachment.EntityId != actor.TaskId
                        || attachment.FileType != FileType.Photo
                        || attachment.DocumentKind != DocumentKind.CompletionPhoto)
                    {
                        return Result.Failure<WorkerAuthorizedPhotoTarget>(CareTaskErrors.NotFound(actor.TaskId));
                    }

                    // 1) Staging / uploaded by caller's current worker session & generation
                    var callerBindingExists = attachment.ActorType == ActorType.WorkerToken
                        && attachment.UploadedBy is null
                        && await context.WorkerPhotoBindings
                            .AsNoTracking()
                            .AnyAsync(
                                b => b.AttachmentId == photoId
                                    && b.CareTaskId == actor.TaskId
                                    && b.WorkerId == actor.WorkerId
                                    && b.WorkerSessionId == actor.SessionId
                                    && b.InvitationGeneration == actor.Generation,
                                innerCt);

                    if (callerBindingExists)
                    {
                        var validCallerStaging = await context.TaskPhotoUploadReservations
                            .AsNoTracking()
                            .AnyAsync(
                                r => r.AttachmentId == photoId
                                    && r.TaskId == actor.TaskId
                                    && (r.Status == UploadReservationStatus.Committed || r.Status == UploadReservationStatus.Referenced)
                                    && r.PurgeClaimedAt == null,
                                innerCt);

                        if (validCallerStaging)
                        {
                            return Result.Success(new WorkerAuthorizedPhotoTarget(
                                attachment.Id,
                                attachment.FileUrl,
                                attachment.FileName,
                                attachment.ContentType));
                        }
                    }

                    // 2) Referenced in ready completion projection (Current or History, Worker or Owner E3.O origin)
                    var head = await context.CareTaskCompletionProjectionHeads
                        .AsNoTracking()
                        .SingleOrDefaultAsync(h => h.CareTaskId == actor.TaskId, innerCt);

                    if (head is null
                        || head.Status != ProjectionHeadStatus.Ready
                        || !head.ActiveDatasetId.HasValue
                        || head.CoveredCompletionRevision != task.CompletionRevision)
                    {
                        return Result.Failure<WorkerAuthorizedPhotoTarget>(CareTaskErrors.NotFound(actor.TaskId));
                    }

                    var projPhotos = await context.CareTaskCompletionProjectionPhotos
                        .AsNoTracking()
                        .Where(p => p.DatasetId == head.ActiveDatasetId.Value && p.AttachmentId == photoId)
                        .ToListAsync(innerCt);

                    if (projPhotos.Count == 0)
                    {
                        return Result.Failure<WorkerAuthorizedPhotoTarget>(CareTaskErrors.NotFound(actor.TaskId));
                    }

                    var first = projPhotos[0];
                    var hasConflictingOriginTags = projPhotos.Any(p =>
                        p.ProvenanceKind != first.ProvenanceKind
                        || p.SourceWorkerSessionId != first.SourceWorkerSessionId
                        || p.SourceOwnerUserId != first.SourceOwnerUserId);

                    bool hasAuthoritativeProof = false;
                    int? sourceGeneration = null;

                    if (first.ProvenanceKind == CompletionPhotoProvenanceKind.WorkerSession
                        && attachment.ActorType == ActorType.WorkerToken
                        && attachment.UploadedBy is null
                        && first.SourceWorkerSessionId is { } sourceSid
                        && sourceSid != Guid.Empty)
                    {
                        var bindingGen = await context.WorkerPhotoBindings
                            .AsNoTracking()
                            .Where(b => b.AttachmentId == photoId
                                && b.CareTaskId == actor.TaskId
                                && b.WorkerSessionId == sourceSid)
                            .Select(b => (int?)b.InvitationGeneration)
                            .FirstOrDefaultAsync(innerCt);

                        if (bindingGen.HasValue)
                        {
                            hasAuthoritativeProof = true;
                            sourceGeneration = bindingGen.Value;
                        }
                        else
                        {
                            hasAuthoritativeProof = await context.WorkerPortalSessions
                                .AsNoTracking()
                                .AnyAsync(
                                    s => s.Id == sourceSid
                                        && s.CareTaskId == actor.TaskId
                                        && s.Purpose == WorkerPortalPurpose.WorkerTask,
                                    innerCt);
                        }
                    }
                    else if (first.ProvenanceKind == CompletionPhotoProvenanceKind.OwnerOrigin
                        && attachment.ActorType == ActorType.User
                        && attachment.UploadedBy is { } uploaderId
                        && first.SourceOwnerUserId is { } expectedOwnerId
                        && uploaderId == expectedOwnerId)
                    {
                        hasAuthoritativeProof = true;
                    }

                    var provenanceDecision = WorkerProjectionPhotoProvenancePolicy.Evaluate(
                        new ProjectionPhotoProvenanceInput(
                            TaskId: actor.TaskId,
                            PhotoId: photoId,
                            ProvenanceKind: first.ProvenanceKind,
                            HasConflictingOriginTags: hasConflictingOriginTags,
                            SourceWorkerSessionId: first.SourceWorkerSessionId,
                            SourceInvitationGeneration: sourceGeneration,
                            SourceOwnerUserId: first.SourceOwnerUserId,
                            AttachmentEntityType: attachment.EntityType,
                            AttachmentEntityId: attachment.EntityId,
                            AttachmentFileType: attachment.FileType,
                            AttachmentDocumentKind: attachment.DocumentKind,
                            AttachmentActorType: attachment.ActorType,
                            HasAuthoritativeProof: hasAuthoritativeProof));

                    if (provenanceDecision.IsFailure)
                    {
                        return Result.Failure<WorkerAuthorizedPhotoTarget>(CareTaskErrors.NotFound(actor.TaskId));
                    }

                    return Result.Success(new WorkerAuthorizedPhotoTarget(
                        attachment.Id,
                        attachment.FileUrl,
                        attachment.FileName,
                        attachment.ContentType));
                },
                ct);
        }
        catch (Exception ex) when (IsDatabaseException(ex))
        {
            return Result.Failure<WorkerAuthorizedPhotoTarget>(WorkerPortalErrors.SecurityStateUnavailable);
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }

    private async Task<Result<(CareTask Task, WorkerTaskSecurityState SecurityState, WorkerPortalSession Session)>>
        ValidateActiveWorkerSessionAsync(
            Guid taskId,
            Guid workerId,
            Guid sessionId,
            int generation,
            bool requireOpenTask,
            bool requireInProgressOnly,
            DateTimeOffset now,
            CancellationToken ct)
    {
        var securityRoot = await context.WorkerSecurityRoots
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == 1, ct);
        if (securityRoot is null)
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, WorkerPortalSession)>(
                WorkerPortalErrors.SecurityStateUnavailable);
        }

        var securityState = await context.WorkerTaskSecurityStates
            .SingleOrDefaultAsync(s => s.CareTaskId == taskId, ct);
        var session = await context.WorkerPortalSessions
            .SingleOrDefaultAsync(s => s.Id == sessionId, ct);

        if (securityState is null
            || securityState.IsClosed
            || securityState.InvitationGeneration != generation
            || !string.Equals(securityState.RestoreEpoch, securityRoot.RestoreEpoch, StringComparison.Ordinal)
            || session is null
            || session.CareTaskId != taskId
            || session.Purpose != WorkerPortalPurpose.WorkerTask
            || session.WorkerId != workerId
            || session.InvitationGeneration != generation
            || !string.Equals(session.RestoreEpoch, securityRoot.RestoreEpoch, StringComparison.Ordinal)
            || session.State != WorkerSessionState.Active
            || session.ExpiresAt <= now)
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, WorkerPortalSession)>(
                WorkerPortalErrors.CredentialRejected);
        }

        var task = await context.CareTasks.SingleOrDefaultAsync(t => t.Id == taskId, ct);
        if (task is null)
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, WorkerPortalSession)>(
                CareTaskErrors.NotFound(taskId));
        }

        if (task.ExecutionMethod != CareTaskExecutionMethod.Worker)
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, WorkerPortalSession)>(
                WorkerPortalErrors.CredentialRejected);
        }

        if (requireInProgressOnly && task.Status != CareTaskStatus.InProgress)
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, WorkerPortalSession)>(
                CareTaskErrors.InvalidStatusTransition);
        }

        if (requireOpenTask && task.Status is not (CareTaskStatus.Scheduled or CareTaskStatus.InProgress))
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, WorkerPortalSession)>(
                CareTaskErrors.InvalidStatusTransition);
        }

        return Result.Success((task, securityState, session));
    }

    private async Task<Result<(
        CareTask Task,
        WorkerTaskSecurityState SecurityState,
        IReadOnlyList<Attachment> OrderedAttachments,
        IReadOnlyList<TaskPhotoUploadReservation> Reservations)>>
        ValidateCompleteCandidatesAsync(
            WorkerTaskActorContext actor,
            IReadOnlyList<Guid> photoAttachmentIds,
            byte[] expectedRowVersion,
            bool trackTaskForUpdate,
            DateTimeOffset now,
            CancellationToken ct)
    {
        var authResult = await ValidateActiveWorkerSessionAsync(
            actor.TaskId,
            actor.WorkerId,
            actor.SessionId,
            actor.Generation,
            requireOpenTask: true,
            requireInProgressOnly: true,
            now,
            ct);
        if (authResult.IsFailure)
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, IReadOnlyList<Attachment>, IReadOnlyList<TaskPhotoUploadReservation>)>(
                authResult.Error);
        }

        var (task, securityState, _) = authResult.Value;
        if (!task.RowVersion.AsSpan().SequenceEqual(expectedRowVersion))
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, IReadOnlyList<Attachment>, IReadOnlyList<TaskPhotoUploadReservation>)>(
                CommonErrors.ConcurrencyConflict);
        }

        if (trackTaskForUpdate)
        {
            context.Entry(task).Property(t => t.RowVersion).OriginalValue = [.. expectedRowVersion];
        }

        var historicPhotoIds = new HashSet<Guid>();
        if (task.CompletionPayload?.History is { Count: > 0 } history)
        {
            foreach (var histRecord in history)
            {
                foreach (var oldPhotoId in histRecord.PhotoAttachmentIds)
                {
                    historicPhotoIds.Add(oldPhotoId);
                }
            }
        }

        if (photoAttachmentIds.Any(historicPhotoIds.Contains))
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, IReadOnlyList<Attachment>, IReadOnlyList<TaskPhotoUploadReservation>)>(
                CareTaskErrors.PhotoAttachment.ReusedHistoricPhoto);
        }

        var attachments = await context.Attachments
            .Where(a => photoAttachmentIds.Contains(a.Id)
                && a.EntityType == "CareTask"
                && a.EntityId == actor.TaskId
                && a.FileType == FileType.Photo
                && a.DocumentKind == DocumentKind.CompletionPhoto
                && a.ActorType == ActorType.WorkerToken
                && a.UploadedBy == null)
            .ToListAsync(ct);

        if (attachments.Count != photoAttachmentIds.Count)
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, IReadOnlyList<Attachment>, IReadOnlyList<TaskPhotoUploadReservation>)>(
                CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var bindings = await context.WorkerPhotoBindings
            .Where(b => photoAttachmentIds.Contains(b.AttachmentId)
                && b.CareTaskId == actor.TaskId
                && b.WorkerId == actor.WorkerId
                && b.WorkerSessionId == actor.SessionId
                && b.InvitationGeneration == actor.Generation)
            .ToListAsync(ct);

        if (bindings.Count != photoAttachmentIds.Count)
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, IReadOnlyList<Attachment>, IReadOnlyList<TaskPhotoUploadReservation>)>(
                CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var reservations = await context.TaskPhotoUploadReservations
            .Where(r => r.AttachmentId.HasValue
                && photoAttachmentIds.Contains(r.AttachmentId.Value)
                && r.TaskId == actor.TaskId
                && r.ActorType == ActorType.WorkerToken
                && r.WorkerSessionId == actor.SessionId
                && r.InvitationGeneration == actor.Generation
                && r.Status == UploadReservationStatus.Committed
                && r.PurgeClaimedAt == null)
            .ToListAsync(ct);

        if (reservations.Count != photoAttachmentIds.Count)
        {
            return Result.Failure<(CareTask, WorkerTaskSecurityState, IReadOnlyList<Attachment>, IReadOnlyList<TaskPhotoUploadReservation>)>(
                CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var attById = attachments.ToDictionary(a => a.Id);
        var ordered = photoAttachmentIds.Select(id => attById[id]).ToArray();

        return Result.Success((
            task,
            securityState,
            (IReadOnlyList<Attachment>)ordered,
            (IReadOnlyList<TaskPhotoUploadReservation>)reservations));
    }

    private async Task<Result> PublishInlineCompletionProjectionAsync(
        CareTask task,
        Guid currentWorkerSessionId,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var payload = task.CompletionPayload;
        if (payload is null || payload.IsEmpty)
        {
            return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
        }

        var orchardOwnerId = await context.MemberOrchards
            .AsNoTracking()
            .Where(o => o.Id == task.MemberOrchardId)
            .Select(o => o.OwnerId)
            .SingleOrDefaultAsync(ct) ?? Guid.Empty;

        var allPhotoIds = new HashSet<Guid>();
        if (payload.Current is not null)
        {
            foreach (var p in payload.Current.PhotoAttachmentIds)
            {
                allPhotoIds.Add(p);
            }
        }

        foreach (var hist in payload.History)
        {
            foreach (var p in hist.PhotoAttachmentIds)
            {
                allPhotoIds.Add(p);
            }
        }

        var attachmentActors = allPhotoIds.Count == 0
            ? new Dictionary<Guid, ActorType>()
            : await context.Attachments
                .AsNoTracking()
                .Where(a => allPhotoIds.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, a => a.ActorType, ct);

        var bindingSessions = allPhotoIds.Count == 0
            ? new Dictionary<Guid, Guid>()
            : await context.WorkerPhotoBindings
                .AsNoTracking()
                .Where(b => allPhotoIds.Contains(b.AttachmentId) && b.CareTaskId == task.Id)
                .ToDictionaryAsync(b => b.AttachmentId, b => b.WorkerSessionId, ct);

        var latestSessionsByWorker = await context.WorkerPortalSessions
            .AsNoTracking()
            .Where(s => s.CareTaskId == task.Id && s.Purpose == WorkerPortalPurpose.WorkerTask && s.WorkerId != null)
            .OrderByDescending(s => s.IssuedAt)
            .Select(s => new { WorkerId = s.WorkerId!.Value, s.Id })
            .ToListAsync(ct);

        var workerSessionLookup = latestSessionsByWorker
            .GroupBy(x => x.WorkerId)
            .ToDictionary(g => g.Key, g => g.First().Id);

        var dataset = CareTaskCompletionDataset.CreateBuilding(task.Id, task.CompletionRevision, now);
        var records = new List<CareTaskCompletionProjectionRecord>();
        var photos = new List<CareTaskCompletionProjectionPhoto>();
        var chunks = new List<CareTaskCompletionProjectionTextChunk>();

        if (payload.Current is not null)
        {
            var curRes = AppendInlineRecordRows(
                dataset.Id,
                CareTaskCompletionProjectionRecord.CurrentRecordOrdinal,
                isCurrent: true,
                payload.Current,
                orchardOwnerId,
                currentWorkerSessionId,
                attachmentActors,
                bindingSessions,
                workerSessionLookup,
                records,
                photos,
                chunks);
            if (curRes.IsFailure)
            {
                return curRes;
            }
        }

        for (var i = 0; i < payload.History.Count; i++)
        {
            var histRes = AppendInlineRecordRows(
                dataset.Id,
                i,
                isCurrent: false,
                payload.History[i],
                orchardOwnerId,
                currentWorkerSessionId: null,
                attachmentActors,
                bindingSessions,
                workerSessionLookup,
                records,
                photos,
                chunks);
            if (histRes.IsFailure)
            {
                return histRes;
            }
        }

        var verify = WorkerCompletionSemanticEquivalenceValidator.Verify(payload, records, photos, chunks);
        if (verify.IsFailure)
        {
            return Result.Failure(verify.Error);
        }

        var sealRes = dataset.Seal(now);
        if (sealRes.IsFailure)
        {
            return sealRes;
        }

        long historyCount = payload.History.Count;
        var hasCurrent = payload.Current is not null;
        var validateRes = dataset.ValidateAndMarkValidated(verify.Value, "v1", historyCount, hasCurrent, now);
        if (validateRes.IsFailure)
        {
            return validateRes;
        }

        var publishDatasetRes = dataset.Publish(task.Id, verify.Value, now);
        if (publishDatasetRes.IsFailure)
        {
            return publishDatasetRes;
        }

        await context.CareTaskCompletionDatasets.AddAsync(dataset, ct);
        if (records.Count > 0)
        {
            await context.CareTaskCompletionProjectionRecords.AddRangeAsync(records, ct);
        }

        if (photos.Count > 0)
        {
            await context.CareTaskCompletionProjectionPhotos.AddRangeAsync(photos, ct);
        }

        if (chunks.Count > 0)
        {
            await context.CareTaskCompletionProjectionTextChunks.AddRangeAsync(chunks, ct);
        }

        var head = await context.CareTaskCompletionProjectionHeads
            .SingleOrDefaultAsync(h => h.CareTaskId == task.Id, ct);

        if (head is null)
        {
            head = CareTaskCompletionProjectionHead.CreateNotReady(task.Id, now);
            await context.CareTaskCompletionProjectionHeads.AddAsync(head, ct);
        }
        else if (head.ActiveDatasetId is { } prevDatasetId && prevDatasetId != dataset.Id)
        {
            var previousDataset = await context.CareTaskCompletionDatasets
                .SingleOrDefaultAsync(d => d.Id == prevDatasetId, ct);
            previousDataset?.BeginRetiredDeleting(now);
        }

        return head.PublishDataset(
            dataset.Id,
            task.CompletionRevision,
            historyCount,
            hasCurrent,
            now);
    }

    private static Result AppendInlineRecordRows(
        Guid datasetId,
        long recordOrdinal,
        bool isCurrent,
        TaskCompletionRecord source,
        Guid ownerId,
        Guid? currentWorkerSessionId,
        Dictionary<Guid, ActorType> attachmentActors,
        Dictionary<Guid, Guid> bindingSessions,
        Dictionary<Guid, Guid> workerSessionLookup,
        List<CareTaskCompletionProjectionRecord> records,
        List<CareTaskCompletionProjectionPhoto> photos,
        List<CareTaskCompletionProjectionTextChunk> chunks)
    {
        var notesChunkRes = WorkerCompletionTextChunker.Chunk(source.CompletionNotes);
        if (notesChunkRes.IsFailure)
        {
            return Result.Failure(notesChunkRes.Error);
        }

        var reworkChunkRes = WorkerCompletionTextChunker.Chunk(source.ReworkReason);
        if (reworkChunkRes.IsFailure)
        {
            return Result.Failure(reworkChunkRes.Error);
        }

        var rec = isCurrent
            ? CareTaskCompletionProjectionRecord.CreateCurrent(
                datasetId,
                source.CompletedAt,
                source.CompletedByWorkerId,
                source.PhotoAttachmentIds.Count,
                notesChunkRes.Value.IsNull,
                notesChunkRes.Value.ChunkCount,
                reworkChunkRes.Value.IsNull,
                reworkChunkRes.Value.ChunkCount,
                source.ReworkRequestedAt,
                source.ReworkRequestedByUserId)
            : CareTaskCompletionProjectionRecord.CreateHistory(
                datasetId,
                recordOrdinal,
                source.CompletedAt,
                source.CompletedByWorkerId,
                source.PhotoAttachmentIds.Count,
                notesChunkRes.Value.IsNull,
                notesChunkRes.Value.ChunkCount,
                reworkChunkRes.Value.IsNull,
                reworkChunkRes.Value.ChunkCount,
                source.ReworkRequestedAt,
                source.ReworkRequestedByUserId);

        records.Add(rec);

        foreach (var slice in notesChunkRes.Value.Chunks)
        {
            chunks.Add(CareTaskCompletionProjectionTextChunk.Create(
                datasetId,
                recordOrdinal,
                "completionNotes",
                slice.ChunkOrdinal,
                slice.Text));
        }

        foreach (var slice in reworkChunkRes.Value.Chunks)
        {
            chunks.Add(CareTaskCompletionProjectionTextChunk.Create(
                datasetId,
                recordOrdinal,
                "reworkReason",
                slice.ChunkOrdinal,
                slice.Text));
        }

        for (var p = 0; p < source.PhotoAttachmentIds.Count; p++)
        {
            var attId = source.PhotoAttachmentIds[p];
            var isWorkerOrigin = attachmentActors.TryGetValue(attId, out var actorType)
                && actorType == ActorType.WorkerToken;

            if (isWorkerOrigin)
            {
                Guid? resolvedSid = bindingSessions.TryGetValue(attId, out var boundSid)
                    ? boundSid
                    : currentWorkerSessionId
                        ?? (source.CompletedByWorkerId.HasValue && workerSessionLookup.TryGetValue(source.CompletedByWorkerId.Value, out var fallbackSid)
                            ? fallbackSid
                            : null);

                if (resolvedSid is null || resolvedSid == Guid.Empty)
                {
                    return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
                }

                photos.Add(CareTaskCompletionProjectionPhoto.CreateWorkerPhoto(
                    datasetId,
                    recordOrdinal,
                    p,
                    attId,
                    resolvedSid.Value));
            }
            else if (ownerId != Guid.Empty)
            {
                photos.Add(CareTaskCompletionProjectionPhoto.CreateOwnerPhoto(
                    datasetId,
                    recordOrdinal,
                    p,
                    attId,
                    ownerId));
            }
            else
            {
                return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
            }
        }

        return Result.Success();
    }

    private static bool IsDatabaseException(Exception ex)
        => ex is DbException or TimeoutException
           || ex.InnerException is DbException or TimeoutException;
}
