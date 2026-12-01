using System.Data;
using System.Data.Common;
using System.Text.Json;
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
/// Manages upload reservation leases, quota accounting, idempotent replay verification,
/// commit-unknown recovery, and atomic Attachment/ChangeHistory finalization for UC-064 Finding photos
/// by reusing <see cref="TaskPhotoUploadReservation"/> with two-tier SQL Server <c>sp_getapplock</c> locks.
/// </summary>
public sealed class FindingPhotoUploadLeaseService(
    IDbContextFactory<ApplicationDbContext> dbContextFactory,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    IOptions<PhotoStorageOptions> options,
    ILogger<FindingPhotoUploadLeaseService> logger) : IFindingPhotoUploadLeaseService
{
    private const string GlobalAppLockResource = "Global_StorageVolume_Accounting";
    private const string FindingEntityType = "Finding";
    private const int MaxPhotosPerFinding = 10;

    private PhotoStorageOptions Options => options.Value;

    public async Task<Result<UploadLeaseResult>> AcquireLeaseAsync(
        Guid orchardId,
        Guid findingId,
        Guid ownerId,
        Guid attemptKey,
        string? idempotencyKey,
        long worstCaseBytes,
        CancellationToken ct = default)
    {
        if (orchardId == Guid.Empty || findingId == Guid.Empty || ownerId == Guid.Empty || attemptKey == Guid.Empty)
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

        var lockResult = await AcquireTwoTierLocksAsync(db, tx, findingId, ct);
        if (lockResult.IsFailure)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<UploadLeaseResult>(lockResult.Error);
        }

        var now = timeProvider.GetUtcNow();

        var orchard = await db.MemberOrchards
            .AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == orchardId, ct);
        if (orchard is null || orchard.OwnerId != ownerId)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<UploadLeaseResult>(MemberOrchardErrors.NotFound(orchardId));
        }

        var finding = await db.Findings
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == findingId && f.MemberOrchardId == orchardId, ct);
        if (finding is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<UploadLeaseResult>(FindingErrors.NotFound(findingId));
        }

        if (normalizedIdemKey is not null)
        {
            var existingByIdem = await db.TaskPhotoUploadReservations
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    r => r.TaskId == findingId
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

        if (finding.Status == FindingStatus.Resolved)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<UploadLeaseResult>(FindingErrors.AlreadyResolved);
        }

        var existingByAttempt = await db.TaskPhotoUploadReservations
            .AsNoTracking()
            .FirstOrDefaultAsync(
                r => r.TaskId == findingId
                    && r.ActorType == ActorType.User
                    && r.WorkerSessionId == null
                    && r.AttemptKey == attemptKey,
                ct);
        if (existingByAttempt is not null)
        {
            if (existingByAttempt.CurrentUserOwnerId == ownerId &&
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

        var committedPhotoCount = await db.Attachments
            .AsNoTracking()
            .CountAsync(
                a => a.EntityType == FindingEntityType &&
                     a.EntityId == findingId &&
                     a.DocumentKind == DocumentKind.FindingPhoto,
                ct);
        if (committedPhotoCount >= MaxPhotosPerFinding)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<UploadLeaseResult>(FindingErrors.TooManyPhotos);
        }

        var accounting = await db.StorageVolumeAccountings
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == StorageVolumeAccounting.SingletonId, ct);
        if (accounting is null ||
            !accounting.LastObservedMetricTimestamp.HasValue ||
            !accounting.LastPhysicalBytesObserved.HasValue ||
            (now - accounting.LastObservedMetricTimestamp.Value) > Options.TelemetryStalenessTolerance ||
            accounting.LastPhysicalBytesObserved.Value >= Options.MaxPhysicalThresholdBytes)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<UploadLeaseResult>(StorageErrors.CapacityUnknownOrExceeded);
        }

        var activeStagingMetrics = await db.TaskPhotoUploadReservations
            .AsNoTracking()
            .Where(r => r.TaskId == findingId
                && r.Status != UploadReservationStatus.Referenced
                && r.Status != UploadReservationStatus.Purged
                && r.ChargeState != ChargeAccountingState.Refunded)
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

        var leaseToken = Guid.NewGuid();
        var storageKey = $"findings/{findingId:N}/{attemptKey:N}/{Guid.NewGuid():N}.bin";
        var expiresAt = now.Add(Options.LeaseTtl);

        var reservation = TaskPhotoUploadReservation.CreateReserved(
            findingId,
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

        var findingLockResult = await AcquireAppLockAsync(db, tx, BuildFindingLockResource(reservation.TaskId), ct);
        if (findingLockResult.IsFailure)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return findingLockResult;
        }

        reservation = await db.TaskPhotoUploadReservations
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == reservationId, ct);

        if (reservation is null || reservation.LeaseToken != leaseToken || reservation.PurgeClaimedAt.HasValue)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure(CareTaskErrors.PhotoAttachment.LeaseFencedOut);
        }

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
        Guid findingId,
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
            findingId == Guid.Empty ||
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

        var lockResult = await AcquireTwoTierLocksAsync(db, tx, findingId, ct);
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
            findingId,
            ownerId,
            attemptKey,
            normalizedHash,
            fileSize,
            fileName,
            contentType,
            allowAlreadyCommittedRecovery: false,
            ct);
    }

    public async Task<bool> FailOrReleaseLeaseAsync(
        Guid reservationId,
        Guid leaseToken,
        Guid findingId,
        UploadReservationStatus terminalStatus = UploadReservationStatus.Cancelled,
        CancellationToken ct = default)
    {
        if (reservationId == Guid.Empty || leaseToken == Guid.Empty || findingId == Guid.Empty)
        {
            return false;
        }

        if (terminalStatus is not (UploadReservationStatus.Cancelled or UploadReservationStatus.Expired or UploadReservationStatus.Purged))
        {
            terminalStatus = UploadReservationStatus.Cancelled;
        }

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var lockResult = await AcquireTwoTierLocksAsync(db, tx, findingId, ct);
        if (lockResult.IsFailure)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return false;
        }

        var reservation = await db.TaskPhotoUploadReservations
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == reservationId && r.TaskId == findingId && r.LeaseToken == leaseToken, ct);

        if (reservation is null ||
            reservation.AttachmentId.HasValue ||
            reservation.PurgeClaimedAt.HasValue ||
            reservation.ChargeState != ChargeAccountingState.Outstanding ||
            reservation.Status is not (UploadReservationStatus.Reserved or UploadReservationStatus.Uploaded))
        {
            await tx.RollbackAsync(CancellationToken.None);
            return false;
        }

        var refundBytes = reservation.ReservedBytes;
        var now = timeProvider.GetUtcNow();

        var updatedRows = await db.TaskPhotoUploadReservations
            .Where(r => r.Id == reservationId
                && r.TaskId == findingId
                && r.LeaseToken == leaseToken
                && r.AttachmentId == null
                && r.PurgeClaimedAt == null
                && r.ChargeState == ChargeAccountingState.Outstanding
                && (r.Status == UploadReservationStatus.Reserved || r.Status == UploadReservationStatus.Uploaded))
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(r => r.Status, terminalStatus)
                    .SetProperty(r => r.ChargeState, ChargeAccountingState.Refunded)
                    .SetProperty(r => r.PurgeCompletedAt, terminalStatus == UploadReservationStatus.Purged ? now : (DateTimeOffset?)null),
                ct);

        if (updatedRows != 1)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return false;
        }

        await db.StorageVolumeAccountings
            .Where(a => a.Id == StorageVolumeAccounting.SingletonId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(
                    a => a.OutstandingWriterLiabilityBytes,
                    a => a.OutstandingWriterLiabilityBytes >= refundBytes
                        ? a.OutstandingWriterLiabilityBytes - refundBytes
                        : 0L),
                ct);

        await tx.CommitAsync(ct);
        return true;
    }

    public async Task<Result<UploadAttemptResolution>> ResolveUploadAttemptAsync(
        Guid findingId,
        Guid ownerId,
        Guid attemptKey,
        string? idempotencyKey,
        CancellationToken ct = default)
    {
        if (findingId == Guid.Empty || ownerId == Guid.Empty || attemptKey == Guid.Empty)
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

            var lockResult = await AcquireAppLockAsync(db, tx, BuildFindingLockResource(findingId), ct);
            if (lockResult.IsFailure)
            {
                await tx.RollbackAsync(CancellationToken.None);
                return Result.Failure<UploadAttemptResolution>(lockResult.Error);
            }

            var existing = await db.TaskPhotoUploadReservations
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    r => r.TaskId == findingId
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
                logger.LogWarning(ex, "Database unavailable while resolving commit-unknown upload attempt for Finding {FindingId}.", findingId);
            }

            return Result.Failure<UploadAttemptResolution>(StorageErrors.DatabaseUnavailable);
        }
    }

    public async Task<Result<FinalizeUploadResult>> ResolveOrRetryFinalizeAsync(
        Guid reservationId,
        Guid leaseToken,
        Guid findingId,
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
            findingId == Guid.Empty ||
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

            var lockResult = await AcquireTwoTierLocksAsync(db, tx, findingId, ct);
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
                findingId,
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
                logger.LogWarning(ex, "Database unavailable while resolving commit-unknown finalization for Finding reservation {ReservationId}.", reservationId);
            }

            return Result.Failure<FinalizeUploadResult>(StorageErrors.CommitAmbiguous);
        }
    }

    public async Task<Result<Guid>> VerifyIdempotentReplayAsync(
        Guid findingId,
        Guid ownerId,
        string idempotencyKey,
        string sha256Hex,
        CancellationToken ct = default)
    {
        if (findingId == Guid.Empty || ownerId == Guid.Empty || string.IsNullOrWhiteSpace(idempotencyKey) || string.IsNullOrWhiteSpace(sha256Hex))
        {
            return Result.Failure<Guid>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        var normalizedKey = idempotencyKey.Trim();
        var normalizedHash = sha256Hex.Trim();

        await using var db = await dbContextFactory.CreateDbContextAsync(ct);

        var reservation = await db.TaskPhotoUploadReservations
            .AsNoTracking()
            .FirstOrDefaultAsync(
                r => r.TaskId == findingId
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

    private async Task<Result<FinalizeUploadResult>> FinalizeCoreAsync(
        ApplicationDbContext db,
        IDbContextTransaction tx,
        Guid reservationId,
        Guid leaseToken,
        Guid findingId,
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
            reservation.TaskId != findingId ||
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

        var finding = await db.Findings
            .AsNoTracking()
            .FirstOrDefaultAsync(f => f.Id == findingId, ct);
        if (finding is null)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<FinalizeUploadResult>(FindingErrors.NotFound(findingId));
        }

        if (finding.Status == FindingStatus.Resolved)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<FinalizeUploadResult>(FindingErrors.AlreadyResolved);
        }

        var committedPhotoCount = await db.Attachments
            .AsNoTracking()
            .CountAsync(
                a => a.EntityType == FindingEntityType &&
                     a.EntityId == findingId &&
                     a.DocumentKind == DocumentKind.FindingPhoto,
                ct);
        if (committedPhotoCount >= MaxPhotosPerFinding)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return Result.Failure<FinalizeUploadResult>(FindingErrors.TooManyPhotos);
        }

        var oldReservedBytes = reservation.ReservedBytes;
        var attachment = Attachment.Create(
            FindingEntityType,
            findingId,
            FileType.Photo,
            DocumentKind.FindingPhoto,
            reservation.StorageKey,
            fileName,
            contentType,
            fileSize,
            ownerId,
            ActorType.User,
            now);

        var history = ChangeHistory.Create(
            FindingEntityType,
            findingId,
            "Update",
            "Photos",
            null,
            JsonSerializer.Serialize(new
            {
                PhotoId = attachment.Id,
                attachment.FileName,
                attachment.ContentType,
                attachment.FileSize
            }),
            null,
            ownerId,
            ActorType.User,
            now,
            clientIpProvider.ClientIp);

        await db.Attachments.AddAsync(attachment, ct);
        await db.ChangeHistories.AddAsync(history, ct);
        await db.SaveChangesAsync(ct);

        var finalizedRows = await db.TaskPhotoUploadReservations
            .Where(r => r.Id == reservationId
                && r.TaskId == findingId
                && r.CurrentUserOwnerId == ownerId
                && r.AttemptKey == attemptKey
                && r.LeaseToken == leaseToken
                && (r.Status == UploadReservationStatus.Reserved || r.Status == UploadReservationStatus.Uploaded)
                && r.ChargeState == ChargeAccountingState.Outstanding
                && r.PurgeClaimedAt == null
                && r.ExpiresAt > now)
            .ExecuteUpdateAsync(
                s => s
                    .SetProperty(r => r.Status, UploadReservationStatus.Referenced)
                    .SetProperty(r => r.ChargeState, ChargeAccountingState.Allocated)
                    .SetProperty(r => r.AttachmentId, (Guid?)attachment.Id)
                    .SetProperty(r => r.PayloadHash, normalizedHash)
                    .SetProperty(r => r.FileSize, (long?)fileSize)
                    .SetProperty(r => r.ReservedBytes, fileSize)
                    .SetProperty(r => r.ReferencedAt, (DateTimeOffset?)now),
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

    private async Task<Result> AcquireTwoTierLocksAsync(
        ApplicationDbContext db,
        IDbContextTransaction tx,
        Guid findingId,
        CancellationToken ct)
    {
        var globalLock = await AcquireAppLockAsync(db, tx, GlobalAppLockResource, ct);
        if (globalLock.IsFailure)
        {
            return globalLock;
        }

        return await AcquireAppLockAsync(db, tx, BuildFindingLockResource(findingId), ct);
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

    private static string BuildFindingLockResource(Guid findingId) => $"Finding_Upload_{findingId:N}";
}
