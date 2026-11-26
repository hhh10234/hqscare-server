using System.Data;
using System.Data.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Options;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Services;

/// <summary>
/// Manages transactional upload reservation leases, quota accounting, idempotent replay verification,
/// commit-unknown recovery, and orphan cleanup on SQL Server using two-tier <c>sp_getapplock</c>
/// serialization and dedicated <see cref="ApplicationDbContext"/> instances (SPEC §5.2 DATA-01..07).
/// </summary>
public sealed class TaskPhotoUploadLeaseService(
    IDbContextFactory<ApplicationDbContext> dbContextFactory,
    IFileStorage fileStorage,
    TimeProvider timeProvider,
    IOptions<PhotoStorageOptions> options,
    ILogger<TaskPhotoUploadLeaseService> logger) : ITaskPhotoUploadLeaseService
{
    private const string GlobalAppLockResource = "Global_StorageVolume_Accounting";

    private PhotoStorageOptions Options => options.Value;

    public async Task<Result<UploadLeaseResult>> AcquireLeaseAsync(
        Guid taskId,
        Guid ownerId,
        Guid attemptKey,
        string? idempotencyKey,
        long worstCaseBytes,
        CancellationToken ct = default)
    {
        if (taskId == Guid.Empty)
        {
            return Result.Failure<UploadLeaseResult>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        if (ownerId == Guid.Empty || attemptKey == Guid.Empty)
        {
            return Result.Failure<UploadLeaseResult>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var normalizedIdemKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey.Trim();
        if (normalizedIdemKey is not null && normalizedIdemKey.Length > TaskPhotoUploadReservation.MaxIdempotencyKeyLength)
        {
            return Result.Failure<UploadLeaseResult>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var reservedBytes = worstCaseBytes > 0 ? worstCaseBytes : Options.WorstCaseReservationBytes;
        if (reservedBytes > Options.WorstCaseReservationBytes)
        {
            return Result.Failure<UploadLeaseResult>(CareTaskErrors.PhotoAttachment.StagingQuotaExceeded);
        }

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var lockResult = await AcquireTwoTierLocksAsync(db, tx, taskId, ct);
        if (lockResult.IsFailure)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<UploadLeaseResult>(lockResult.Error);
        }

        var now = timeProvider.GetUtcNow();

        // Check existing idempotency key within task + owner scope before charging any quota (DATA-03).
        if (normalizedIdemKey is not null)
        {
            var existingByIdem = await db.TaskPhotoUploadReservations
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    r => r.TaskId == taskId
                        && r.ActorType == ActorType.User
                        && r.WorkerSessionId == null
                        && r.CurrentUserOwnerId == ownerId
                        && r.IdempotencyKey == normalizedIdemKey,
                    ct);

            if (existingByIdem is not null)
            {
                if (existingByIdem.Status is UploadReservationStatus.Reserved or UploadReservationStatus.Uploaded)
                {
                    await tx.RollbackAsync(CancellationToken.None);
                    return existingByIdem.ExpiresAt <= now
                        ? Result.Failure<UploadLeaseResult>(CareTaskErrors.PhotoAttachment.LeaseExpired)
                        : Result.Failure<UploadLeaseResult>(CareTaskErrors.PhotoAttachment.UploadInProgress);
                }

                if (existingByIdem.Status is UploadReservationStatus.Committed or UploadReservationStatus.Referenced)
                {
                    await tx.CommitAsync(ct);
                    return Result.Success(new UploadLeaseResult(
                        existingByIdem.Id,
                        existingByIdem.LeaseToken,
                        existingByIdem.AttemptKey,
                        existingByIdem.StorageKey,
                        IsReplayPending: true,
                        existingByIdem.ExpiresAt));
                }

                await tx.RollbackAsync(CancellationToken.None);
                return Result.Failure<UploadLeaseResult>(CareTaskErrors.PhotoAttachment.LeaseExpired);
            }
        }

        // Check duplicate attempt identity if caller retries the exact same attemptKey before idempotency check.
        var existingByAttempt = await db.TaskPhotoUploadReservations
            .AsNoTracking()
            .FirstOrDefaultAsync(
                r => r.TaskId == taskId
                    && r.ActorType == ActorType.User
                    && r.WorkerSessionId == null
                    && r.AttemptKey == attemptKey,
                ct);
        if (existingByAttempt is not null)
        {
            if (existingByAttempt.ActorType == ActorType.User &&
                existingByAttempt.WorkerSessionId is null &&
                existingByAttempt.CurrentUserOwnerId == ownerId &&
                existingByAttempt.Status is UploadReservationStatus.Reserved or UploadReservationStatus.Uploaded &&
                existingByAttempt.ExpiresAt > now)
            {
                await tx.CommitAsync(ct);
                return Result.Success(new UploadLeaseResult(
                    existingByAttempt.Id,
                    existingByAttempt.LeaseToken,
                    existingByAttempt.AttemptKey,
                    existingByAttempt.StorageKey,
                    IsReplayPending: false,
                    existingByAttempt.ExpiresAt));
            }

            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<UploadLeaseResult>(CareTaskErrors.PhotoAttachment.LeaseFencedOut);
        }

        var taskExists = await db.CareTasks.AsNoTracking().AnyAsync(t => t.Id == taskId, ct);
        if (!taskExists)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<UploadLeaseResult>(CareTaskErrors.NotFound(taskId));
        }

        var accounting = await db.StorageVolumeAccountings
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == StorageVolumeAccounting.SingletonId, ct);

        if (accounting is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<UploadLeaseResult>(StorageErrors.CapacityUnknownOrExceeded);
        }

        // Gate 1 (ERR-24 / 503): Physical telemetry freshness and hard ceiling.
        if (!accounting.LastObservedMetricTimestamp.HasValue ||
            !accounting.LastPhysicalBytesObserved.HasValue ||
            (now - accounting.LastObservedMetricTimestamp.Value) > Options.TelemetryStalenessTolerance ||
            accounting.LastPhysicalBytesObserved.Value >= Options.MaxPhysicalThresholdBytes)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<UploadLeaseResult>(StorageErrors.CapacityUnknownOrExceeded);
        }

        // Gate 2 (ERR-16 / 400): Per-task unreferenced staging quota (includes Expired/Cancelled/Claimed/ManualReconcile).
        var activeStagingMetrics = await db.TaskPhotoUploadReservations
            .AsNoTracking()
            .Where(r => r.TaskId == taskId
                && r.Status != UploadReservationStatus.Referenced
                && r.Status != UploadReservationStatus.Purged)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Count = g.Count(),
                TotalBytes = g.Sum(r => r.ReservedBytes)
            })
            .FirstOrDefaultAsync(ct);

        var currentSlots = activeStagingMetrics?.Count ?? 0;
        var currentStagingBytes = activeStagingMetrics?.TotalBytes ?? 0L;
        if (currentSlots + 1 > Options.MaxStagingSlotsPerTask ||
            currentStagingBytes + reservedBytes > Options.MaxStagingBytesPerTask)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<UploadLeaseResult>(CareTaskErrors.PhotoAttachment.StagingQuotaExceeded);
        }

        // Gate 3 (ERR-23 / 507): Global logical volume ceiling.
        var effectiveMaxLogical = Math.Min(accounting.MaxVolumeBytes, Options.MaxLogicalVolumeBytes);
        if (accounting.TotalAllocatedBytes + accounting.OutstandingWriterLiabilityBytes + reservedBytes > effectiveMaxLogical)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<UploadLeaseResult>(new StorageLogicalCapacityExceededError(
                accounting.TotalAllocatedBytes,
                accounting.OutstandingWriterLiabilityBytes,
                reservedBytes,
                effectiveMaxLogical));
        }

        // Gate 4 (ERR-22 / 429): UTC daily ingestion ceiling.
        var utcToday = DateOnly.FromDateTime(now.UtcDateTime);
        var dailyLedger = await db.DailyStorageIngestionLedgers
            .AsNoTracking()
            .FirstOrDefaultAsync(d => d.DateUtc == utcToday, ct);

        var currentDailyBytes = dailyLedger?.IngestedBytes ?? 0L;
        var dailyLimit = dailyLedger?.MaxDailyIngestionBytes ?? Options.MaxDailyIngestionBytes;
        if (currentDailyBytes + reservedBytes > dailyLimit)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<UploadLeaseResult>(StorageErrors.DailyIngestionCeilingExceeded);
        }

        // Persist lease, global outstanding liability, and UTC daily charge atomically.
        var leaseToken = Guid.NewGuid();
        var storageKey = $"care-tasks/{taskId:N}/{attemptKey:N}/{Guid.NewGuid():N}.bin";
        var expiresAt = now.Add(Options.LeaseTtl);

        var reservation = TaskPhotoUploadReservation.CreateReserved(
            taskId,
            ownerId,
            normalizedIdemKey,
            storageKey,
            reservedBytes,
            attemptKey,
            leaseToken,
            now,
            expiresAt);

        await db.TaskPhotoUploadReservations.AddAsync(reservation, ct);

        if (dailyLedger is null)
        {
            await db.DailyStorageIngestionLedgers.AddAsync(
                DailyStorageIngestionLedger.Create(utcToday, reservedBytes, Options.MaxDailyIngestionBytes),
                ct);
        }
        else
        {
            await db.DailyStorageIngestionLedgers
                .Where(d => d.DateUtc == utcToday)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(d => d.IngestedBytes, d => d.IngestedBytes + reservedBytes),
                    ct);
        }

        await db.StorageVolumeAccountings
            .Where(a => a.Id == StorageVolumeAccounting.SingletonId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(
                    a => a.OutstandingWriterLiabilityBytes,
                    a => a.OutstandingWriterLiabilityBytes + reservedBytes),
                ct);

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return Result.Success(new UploadLeaseResult(
            reservation.Id,
            leaseToken,
            attemptKey,
            storageKey,
            IsReplayPending: false,
            expiresAt));
    }

    public async Task<Result> ReconcileActualSizeAsync(
        Guid reservationId,
        Guid leaseToken,
        long actualBytes,
        string sha256Hex,
        CancellationToken ct = default)
    {
        if (reservationId == Guid.Empty || leaseToken == Guid.Empty || actualBytes <= 0 || string.IsNullOrWhiteSpace(sha256Hex))
        {
            return Result.Failure(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var normalizedHash = sha256Hex.Trim();
        if (normalizedHash.Length > TaskPhotoUploadReservation.MaxPayloadHashLength)
        {
            return Result.Failure(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        // Acquire Global lock first to preserve canonical Global -> Task ordering.
        var globalLockResult = await AcquireAppLockAsync(db, tx, GlobalAppLockResource, ct);
        if (globalLockResult.IsFailure)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return globalLockResult;
        }

        var reservation = await db.TaskPhotoUploadReservations
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == reservationId, ct);

        if (reservation is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure(CareTaskErrors.PhotoAttachment.LeaseFencedOut);
        }

        var taskLockResult = await AcquireAppLockAsync(db, tx, BuildTaskLockResource(reservation.TaskId), ct);
        if (taskLockResult.IsFailure)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return taskLockResult;
        }

        reservation = await db.TaskPhotoUploadReservations
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == reservationId, ct);

        if (reservation is null || reservation.LeaseToken != leaseToken)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure(CareTaskErrors.PhotoAttachment.LeaseFencedOut);
        }

        if (reservation.PurgeClaimedAt.HasValue)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure(CareTaskErrors.PhotoAttachment.LeaseFencedOut);
        }

        // Idempotent replay when already reconciled with matching size and SHA-256 hash (DATA-04).
        if (reservation.Status == UploadReservationStatus.Uploaded &&
            reservation.ChargeState == ChargeAccountingState.Outstanding)
        {
            if (reservation.FileSize == actualBytes &&
                string.Equals(reservation.PayloadHash, normalizedHash, StringComparison.OrdinalIgnoreCase))
            {
                await tx.CommitAsync(ct);
                return Result.Success();
            }

            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure(CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch);
        }

        if (reservation.Status != UploadReservationStatus.Reserved ||
            reservation.ChargeState != ChargeAccountingState.Outstanding)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure(CareTaskErrors.PhotoAttachment.LeaseFencedOut);
        }

        if (actualBytes > reservation.ReservedBytes)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var oldReservedBytes = reservation.ReservedBytes;
        var updatedRows = await db.TaskPhotoUploadReservations
            .Where(r => r.Id == reservationId
                && r.Status == UploadReservationStatus.Reserved
                && r.ChargeState == ChargeAccountingState.Outstanding
                && r.LeaseToken == leaseToken
                && r.PurgeClaimedAt == null)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(r => r.Status, UploadReservationStatus.Uploaded)
                    .SetProperty(r => r.PayloadHash, normalizedHash)
                    .SetProperty(r => r.ReservedBytes, actualBytes)
                    .SetProperty(r => r.FileSize, (long?)actualBytes),
                ct);

        if (updatedRows != 1)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure(CareTaskErrors.PhotoAttachment.LeaseFencedOut);
        }

        var delta = oldReservedBytes - actualBytes;
        if (delta != 0)
        {
            await db.StorageVolumeAccountings
                .Where(a => a.Id == StorageVolumeAccounting.SingletonId)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(
                        a => a.OutstandingWriterLiabilityBytes,
                        a => a.OutstandingWriterLiabilityBytes >= delta
                            ? a.OutstandingWriterLiabilityBytes - delta
                            : 0L),
                    ct);
        }

        await tx.CommitAsync(ct);
        return Result.Success();
    }

    public async Task<Result<FinalizeUploadResult>> FinalizeUploadAsync(
        Guid reservationId,
        Guid leaseToken,
        Guid taskId,
        Guid ownerId,
        Guid attemptKey,
        string sha256Hex,
        long fileSize,
        string fileName,
        string contentType,
        CancellationToken ct = default)
    {
        if (reservationId == Guid.Empty ||
            leaseToken == Guid.Empty ||
            taskId == Guid.Empty ||
            ownerId == Guid.Empty ||
            attemptKey == Guid.Empty ||
            fileSize <= 0 ||
            string.IsNullOrWhiteSpace(sha256Hex) ||
            string.IsNullOrWhiteSpace(fileName) ||
            string.IsNullOrWhiteSpace(contentType))
        {
            return Result.Failure<FinalizeUploadResult>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var normalizedHash = sha256Hex.Trim();

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var lockResult = await AcquireTwoTierLocksAsync(db, tx, taskId, ct);
        if (lockResult.IsFailure)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<FinalizeUploadResult>(lockResult.Error);
        }

        return await FinalizeCoreAsync(
            db,
            tx,
            reservationId,
            leaseToken,
            taskId,
            ownerId,
            attemptKey,
            normalizedHash,
            fileSize,
            fileName,
            contentType,
            allowAlreadyCommittedRecovery: false,
            ct);
    }

    public async Task<Result<UploadAttemptResolution>> ResolveUploadAttemptAsync(
        Guid taskId,
        Guid ownerId,
        Guid attemptKey,
        string? idempotencyKey,
        CancellationToken ct = default)
    {
        if (taskId == Guid.Empty || ownerId == Guid.Empty || attemptKey == Guid.Empty)
        {
            return Result.Failure<UploadAttemptResolution>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        if (!string.IsNullOrWhiteSpace(idempotencyKey) &&
            idempotencyKey.Trim().Length > TaskPhotoUploadReservation.MaxIdempotencyKeyLength)
        {
            return Result.Failure<UploadAttemptResolution>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        try
        {
            await using var db = await dbContextFactory.CreateDbContextAsync(ct);
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

            var lockResult = await AcquireAppLockAsync(db, tx, BuildTaskLockResource(taskId), ct);
            if (lockResult.IsFailure)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return Result.Failure<UploadAttemptResolution>(lockResult.Error);
            }

            var existing = await db.TaskPhotoUploadReservations
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    r => r.TaskId == taskId
                        && r.ActorType == ActorType.User
                        && r.WorkerSessionId == null
                        && r.CurrentUserOwnerId == ownerId
                        && r.AttemptKey == attemptKey,
                    ct);

            await tx.CommitAsync(ct);

            if (existing is null)
            {
                return Result.Success(new UploadAttemptResolution(false, null, null, null, null));
            }

            return Result.Success(new UploadAttemptResolution(
                true,
                existing.Id,
                existing.LeaseToken,
                existing.Status,
                existing.AttachmentId));
        }
        catch (Exception ex) when (ex is DbException or DbUpdateException or InvalidOperationException or TimeoutException)
        {
            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning(ex, "Database unavailable while resolving commit-unknown upload attempt for task {TaskId}.", taskId);
            }

            return Result.Failure<UploadAttemptResolution>(StorageErrors.DatabaseUnavailable);
        }
    }

    public async Task<Result<FinalizeUploadResult>> ResolveOrRetryFinalizeAsync(
        Guid reservationId,
        Guid leaseToken,
        Guid taskId,
        Guid ownerId,
        Guid attemptKey,
        string sha256Hex,
        long fileSize,
        string fileName,
        string contentType,
        CancellationToken ct = default)
    {
        if (reservationId == Guid.Empty ||
            leaseToken == Guid.Empty ||
            taskId == Guid.Empty ||
            ownerId == Guid.Empty ||
            attemptKey == Guid.Empty ||
            fileSize <= 0 ||
            string.IsNullOrWhiteSpace(sha256Hex) ||
            string.IsNullOrWhiteSpace(fileName) ||
            string.IsNullOrWhiteSpace(contentType))
        {
            return Result.Failure<FinalizeUploadResult>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var normalizedHash = sha256Hex.Trim();

        try
        {
            await using var db = await dbContextFactory.CreateDbContextAsync(ct);
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

            var lockResult = await AcquireTwoTierLocksAsync(db, tx, taskId, ct);
            if (lockResult.IsFailure)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return Result.Failure<FinalizeUploadResult>(lockResult.Error);
            }

            return await FinalizeCoreAsync(
                db,
                tx,
                reservationId,
                leaseToken,
                taskId,
                ownerId,
                attemptKey,
                normalizedHash,
                fileSize,
                fileName,
                contentType,
                allowAlreadyCommittedRecovery: true,
                ct);
        }
        catch (Exception ex) when (ex is DbException or DbUpdateException or InvalidOperationException or TimeoutException)
        {
            if (logger.IsEnabled(LogLevel.Warning))
            {
                logger.LogWarning(ex, "Database unavailable while resolving commit-unknown finalization for reservation {ReservationId}.", reservationId);
            }

            return Result.Failure<FinalizeUploadResult>(StorageErrors.CommitAmbiguous);
        }
    }

    public async Task<Result<Guid>> VerifyIdempotentReplayAsync(
        Guid taskId,
        Guid ownerId,
        string idempotencyKey,
        string sha256Hex,
        CancellationToken ct = default)
    {
        if (taskId == Guid.Empty || ownerId == Guid.Empty || string.IsNullOrWhiteSpace(idempotencyKey) || string.IsNullOrWhiteSpace(sha256Hex))
        {
            return Result.Failure<Guid>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var normalizedKey = idempotencyKey.Trim();
        var normalizedHash = sha256Hex.Trim();

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);

        var reservation = await db.TaskPhotoUploadReservations
            .AsNoTracking()
            .FirstOrDefaultAsync(
                r => r.TaskId == taskId
                    && r.ActorType == ActorType.User
                    && r.WorkerSessionId == null
                    && r.CurrentUserOwnerId == ownerId
                    && r.IdempotencyKey == normalizedKey,
                ct);

        if (reservation is null ||
            reservation.Status is UploadReservationStatus.Expired or UploadReservationStatus.Cancelled or UploadReservationStatus.Purged)
        {
            return Result.Failure<Guid>(CareTaskErrors.PhotoAttachment.LeaseExpired);
        }

        if (reservation.Status is UploadReservationStatus.Reserved or UploadReservationStatus.Uploaded)
        {
            return Result.Failure<Guid>(CareTaskErrors.PhotoAttachment.UploadInProgress);
        }

        if (!string.Equals(reservation.PayloadHash, normalizedHash, StringComparison.OrdinalIgnoreCase))
        {
            return Result.Failure<Guid>(CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch);
        }

        if (!reservation.AttachmentId.HasValue)
        {
            return Result.Failure<Guid>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        return Result.Success(reservation.AttachmentId.Value);
    }

    public async Task<Result> MarkAttachmentsReferencedAsync(
        Guid taskId,
        Guid ownerId,
        IReadOnlyCollection<Guid> attachmentIds,
        CancellationToken ct = default)
    {
        if (taskId == Guid.Empty || ownerId == Guid.Empty || attachmentIds is null || attachmentIds.Count == 0)
        {
            return Result.Failure(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var distinctIds = attachmentIds.Where(id => id != Guid.Empty).Distinct().ToList();
        if (distinctIds.Count != attachmentIds.Count)
        {
            return Result.Failure(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var lockResult = await AcquireAppLockAsync(db, tx, BuildTaskLockResource(taskId), ct);
        if (lockResult.IsFailure)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return lockResult;
        }

        var now = timeProvider.GetUtcNow();
        var affected = await db.TaskPhotoUploadReservations
            .Where(r => r.TaskId == taskId
                && r.ActorType == ActorType.User
                && r.WorkerSessionId == null
                && r.CurrentUserOwnerId == ownerId
                && r.AttachmentId.HasValue
                && distinctIds.Contains(r.AttachmentId.Value)
                && r.Status == UploadReservationStatus.Committed
                && r.ChargeState == ChargeAccountingState.Allocated
                && r.PurgeClaimedAt == null)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(r => r.Status, UploadReservationStatus.Referenced)
                    .SetProperty(r => r.ReferencedAt, (DateTimeOffset?)now),
                ct);

        if (affected != distinctIds.Count)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        await tx.CommitAsync(ct);
        return Result.Success();
    }

    public async Task<Result> EvaluateExpiredUnfinalizedAsync(
        Guid reservationId,
        CancellationToken ct = default)
    {
        if (reservationId == Guid.Empty)
        {
            return Result.Failure(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        TaskPhotoUploadReservation? snapshot;
        await using (var readDb = await dbContextFactory.CreateDbContextAsync(ct))
        {
            snapshot = await readDb.TaskPhotoUploadReservations
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == reservationId, ct);
        }

        if (snapshot is null)
        {
            return Result.Failure(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var now = timeProvider.GetUtcNow();
        if (snapshot.Status is UploadReservationStatus.Committed or UploadReservationStatus.Referenced or UploadReservationStatus.Purged ||
            snapshot.ExpiresAt > now)
        {
            return Result.Success();
        }

        // Fence outside SQL transaction before recording Ambiguous/Confirmed outcome (DATA-02, DATA-06).
        var termination = await fileStorage.TerminateAndFenceWriterAsync(snapshot.StorageKey, snapshot.AttemptKey, ct);
        var markManualReconciliation = termination != StorageTerminationResult.ConfirmedTerminated;

        await using var writeDb = await dbContextFactory.CreateDbContextAsync(ct);
        await using var tx = await writeDb.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var lockResult = await AcquireAppLockAsync(writeDb, tx, BuildTaskLockResource(snapshot.TaskId), ct);
        if (lockResult.IsFailure)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return lockResult;
        }

        await writeDb.TaskPhotoUploadReservations
            .Where(r => r.Id == reservationId
                && r.ChargeState == ChargeAccountingState.Outstanding
                && (r.Status == UploadReservationStatus.Reserved
                    || r.Status == UploadReservationStatus.Uploaded
                    || r.Status == UploadReservationStatus.Expired
                    || r.Status == UploadReservationStatus.Cancelled))
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(r => r.Status, UploadReservationStatus.Expired)
                    .SetProperty(r => r.RequiresManualReconciliation, r => r.RequiresManualReconciliation || markManualReconciliation),
                ct);

        await tx.CommitAsync(ct);
        return Result.Success();
    }

    public async Task<int> ClaimExpiredForCleanupAsync(
        Guid taskId,
        Guid workerClaimToken,
        CancellationToken ct = default)
    {
        if (taskId == Guid.Empty || workerClaimToken == Guid.Empty)
        {
            return 0;
        }

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var lockResult = await AcquireAppLockAsync(db, tx, BuildTaskLockResource(taskId), ct);
        if (lockResult.IsFailure)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return 0;
        }

        var now = timeProvider.GetUtcNow();
        var quarantineCutoff = now - Options.OrphanQuarantineWindow;
        var takeoverCutoff = now - Options.CleanupClaimTakeoverTimeout;

        var claimed = await db.TaskPhotoUploadReservations
            .Where(r => r.TaskId == taskId
                && r.Status != UploadReservationStatus.Referenced
                && r.Status != UploadReservationStatus.Purged
                && !r.RequiresManualReconciliation
                && r.ExpiresAt <= quarantineCutoff
                && (r.PurgeClaimedAt == null || r.PurgeClaimedAt <= takeoverCutoff))
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(r => r.PurgeClaimedAt, (DateTimeOffset?)now)
                    .SetProperty(r => r.PurgeClaimToken, (Guid?)workerClaimToken),
                ct);

        await tx.CommitAsync(ct);
        return claimed;
    }

    public async Task<Result<bool>> ExecuteCleanupPurgeAndRefundAsync(
        Guid reservationId,
        Guid workerClaimToken,
        CancellationToken ct = default)
    {
        if (reservationId == Guid.Empty || workerClaimToken == Guid.Empty)
        {
            return Result.Success(false);
        }

        // Phase 1: Short snapshot read with no open transaction held during external storage I/O.
        TaskPhotoUploadReservation? snapshot;
        await using (var readDb = await dbContextFactory.CreateDbContextAsync(ct))
        {
            snapshot = await readDb.TaskPhotoUploadReservations
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == reservationId, ct);
        }

        if (snapshot is null ||
            snapshot.RequiresManualReconciliation ||
            snapshot.Status is UploadReservationStatus.Referenced or UploadReservationStatus.Purged ||
            snapshot.ChargeState == ChargeAccountingState.Refunded ||
            !snapshot.PurgeClaimedAt.HasValue ||
            snapshot.PurgeClaimToken != workerClaimToken)
        {
            return Result.Success(false);
        }

        // Phase 2: External termination fence & physical delete strictly OUTSIDE any SQL transaction (DATA-05).
        if (snapshot.ChargeState == ChargeAccountingState.Outstanding)
        {
            var terminationResult = await fileStorage.TerminateAndFenceWriterAsync(
                snapshot.StorageKey,
                snapshot.AttemptKey,
                ct);

            if (terminationResult != StorageTerminationResult.ConfirmedTerminated)
            {
                await MarkManualReconciliationRequiredAsync(reservationId, snapshot.TaskId, ct);
                return Result.Success(false);
            }
        }

        // DeleteIfExistsAsync returns false only when the blob is already absent (never uploaded or
        // already deleted before a crashed DB commit), and throws on storage outages so quota stays protected.
        _ = await fileStorage.DeleteIfExistsAsync(snapshot.StorageKey, ct);

        // Phase 3: Atomic CAS transition and exact-once logical quota refund under Global -> Task locks.
        await using var writeDb = await dbContextFactory.CreateDbContextAsync(ct);
        await using var tx = await writeDb.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var lockResult = await AcquireTwoTierLocksAsync(writeDb, tx, snapshot.TaskId, ct);
        if (lockResult.IsFailure)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<bool>(lockResult.Error);
        }

        var current = await writeDb.TaskPhotoUploadReservations
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == reservationId, ct);

        if (current is null ||
            current.RequiresManualReconciliation ||
            current.Status is UploadReservationStatus.Referenced or UploadReservationStatus.Purged ||
            current.ChargeState == ChargeAccountingState.Refunded ||
            !current.PurgeClaimedAt.HasValue ||
            current.PurgeClaimToken != workerClaimToken)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Success(false);
        }

        var expectedChargeState = current.ChargeState;
        var refundBytes = current.ReservedBytes;
        var now = timeProvider.GetUtcNow();

        var purgedRows = await writeDb.TaskPhotoUploadReservations
            .Where(r => r.Id == reservationId
                && r.PurgeClaimToken == workerClaimToken
                && r.PurgeClaimedAt != null
                && !r.RequiresManualReconciliation
                && r.Status != UploadReservationStatus.Referenced
                && r.Status != UploadReservationStatus.Purged
                && r.ChargeState == expectedChargeState)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(r => r.Status, UploadReservationStatus.Purged)
                    .SetProperty(r => r.ChargeState, ChargeAccountingState.Refunded)
                    .SetProperty(r => r.PurgeCompletedAt, (DateTimeOffset?)now),
                ct);

        if (purgedRows != 1)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Success(false);
        }

        if (expectedChargeState == ChargeAccountingState.Outstanding)
        {
            await writeDb.StorageVolumeAccountings
                .Where(a => a.Id == StorageVolumeAccounting.SingletonId)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(
                        a => a.OutstandingWriterLiabilityBytes,
                        a => a.OutstandingWriterLiabilityBytes >= refundBytes
                            ? a.OutstandingWriterLiabilityBytes - refundBytes
                            : 0L),
                    ct);
        }
        else if (expectedChargeState == ChargeAccountingState.Allocated)
        {
            await writeDb.StorageVolumeAccountings
                .Where(a => a.Id == StorageVolumeAccounting.SingletonId)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(
                        a => a.TotalAllocatedBytes,
                        a => a.TotalAllocatedBytes >= refundBytes
                            ? a.TotalAllocatedBytes - refundBytes
                            : 0L),
                    ct);
        }

        await tx.CommitAsync(ct);
        return Result.Success(true);
    }

    private async Task<Result<FinalizeUploadResult>> FinalizeCoreAsync(
        ApplicationDbContext db,
        IDbContextTransaction tx,
        Guid reservationId,
        Guid leaseToken,
        Guid taskId,
        Guid ownerId,
        Guid attemptKey,
        string normalizedHash,
        long fileSize,
        string fileName,
        string contentType,
        bool allowAlreadyCommittedRecovery,
        CancellationToken ct)
    {
        var reservation = await db.TaskPhotoUploadReservations
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == reservationId, ct);

        if (reservation is null ||
            reservation.TaskId != taskId ||
            reservation.CurrentUserOwnerId != ownerId ||
            reservation.AttemptKey != attemptKey ||
            reservation.LeaseToken != leaseToken)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<FinalizeUploadResult>(CareTaskErrors.PhotoAttachment.LeaseFencedOut);
        }

        if (allowAlreadyCommittedRecovery &&
            reservation.Status is UploadReservationStatus.Committed or UploadReservationStatus.Referenced &&
            reservation.AttachmentId.HasValue)
        {
            if (!string.Equals(reservation.PayloadHash, normalizedHash, StringComparison.OrdinalIgnoreCase))
            {
                await tx.RollbackAsync(CancellationToken.None);
                return Result.Failure<FinalizeUploadResult>(CareTaskErrors.PhotoAttachment.IdempotencyKeyPayloadMismatch);
            }

            var existingAttachment = await db.Attachments
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.Id == reservation.AttachmentId.Value, ct);

            if (existingAttachment is null)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return Result.Failure<FinalizeUploadResult>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
            }

            await tx.CommitAsync(ct);
            return Result.Success(new FinalizeUploadResult(
                existingAttachment.Id,
                existingAttachment.FileUrl,
                existingAttachment.FileSize));
        }

        if (reservation.PurgeClaimedAt.HasValue)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<FinalizeUploadResult>(CareTaskErrors.PhotoAttachment.LeaseFencedOut);
        }

        var now = timeProvider.GetUtcNow();
        if (reservation.Status is UploadReservationStatus.Expired or UploadReservationStatus.Cancelled or UploadReservationStatus.Purged ||
            reservation.ExpiresAt <= now)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<FinalizeUploadResult>(CareTaskErrors.PhotoAttachment.LeaseExpired);
        }

        if ((reservation.Status != UploadReservationStatus.Reserved && reservation.Status != UploadReservationStatus.Uploaded) ||
            reservation.ChargeState != ChargeAccountingState.Outstanding)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<FinalizeUploadResult>(CareTaskErrors.PhotoAttachment.LeaseFencedOut);
        }

        var oldReservedBytes = reservation.ReservedBytes;
        var attachment = Attachment.Create(
            "CareTask",
            taskId,
            FileType.Photo,
            DocumentKind.CompletionPhoto,
            reservation.StorageKey,
            fileName,
            contentType,
            fileSize,
            ownerId,
            ActorType.User,
            now);

        await db.Attachments.AddAsync(attachment, ct);
        await db.SaveChangesAsync(ct);

        var finalizedRows = await db.TaskPhotoUploadReservations
            .Where(r => r.Id == reservationId
                && r.TaskId == taskId
                && r.CurrentUserOwnerId == ownerId
                && r.AttemptKey == attemptKey
                && r.LeaseToken == leaseToken
                && (r.Status == UploadReservationStatus.Reserved || r.Status == UploadReservationStatus.Uploaded)
                && r.ChargeState == ChargeAccountingState.Outstanding
                && r.PurgeClaimedAt == null
                && r.ExpiresAt > now)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(r => r.Status, UploadReservationStatus.Committed)
                    .SetProperty(r => r.ChargeState, ChargeAccountingState.Allocated)
                    .SetProperty(r => r.AttachmentId, (Guid?)attachment.Id)
                    .SetProperty(r => r.PayloadHash, normalizedHash)
                    .SetProperty(r => r.FileSize, (long?)fileSize)
                    .SetProperty(r => r.ReservedBytes, fileSize),
                ct);

        if (finalizedRows != 1)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<FinalizeUploadResult>(CareTaskErrors.PhotoAttachment.LeaseFencedOut);
        }

        await db.StorageVolumeAccountings
            .Where(a => a.Id == StorageVolumeAccounting.SingletonId)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(
                        a => a.OutstandingWriterLiabilityBytes,
                        a => a.OutstandingWriterLiabilityBytes >= oldReservedBytes
                            ? a.OutstandingWriterLiabilityBytes - oldReservedBytes
                            : 0L)
                    .SetProperty(
                        a => a.TotalAllocatedBytes,
                        a => a.TotalAllocatedBytes + fileSize),
                ct);

        await tx.CommitAsync(ct);
        return Result.Success(new FinalizeUploadResult(attachment.Id, attachment.FileUrl, attachment.FileSize));
    }

    private async Task MarkManualReconciliationRequiredAsync(Guid reservationId, Guid taskId, CancellationToken ct)
    {
        await using var writeDb = await dbContextFactory.CreateDbContextAsync(ct);
        await using var tx = await writeDb.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var lockResult = await AcquireAppLockAsync(writeDb, tx, BuildTaskLockResource(taskId), ct);
        if (lockResult.IsFailure)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return;
        }

        await writeDb.TaskPhotoUploadReservations
            .Where(r => r.Id == reservationId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(r => r.RequiresManualReconciliation, true),
                ct);

        await tx.CommitAsync(ct);
    }

    private async Task<Result> AcquireTwoTierLocksAsync(
        ApplicationDbContext db,
        IDbContextTransaction tx,
        Guid taskId,
        CancellationToken ct)
    {
        var globalLock = await AcquireAppLockAsync(db, tx, GlobalAppLockResource, ct);
        if (globalLock.IsFailure)
        {
            return globalLock;
        }

        return await AcquireAppLockAsync(db, tx, BuildTaskLockResource(taskId), ct);
    }

    private async Task<Result> AcquireAppLockAsync(
        ApplicationDbContext db,
        IDbContextTransaction tx,
        string resourceName,
        CancellationToken ct) =>
        await SqlServerAppLockHelper.AcquireAsync(
            db,
            tx,
            resourceName,
            Options.AppLockTimeoutMs,
            timeProvider,
            logger,
            ct);

    private static string BuildTaskLockResource(Guid taskId) => $"CareTask_PhotoUpload_{taskId:N}";
}
