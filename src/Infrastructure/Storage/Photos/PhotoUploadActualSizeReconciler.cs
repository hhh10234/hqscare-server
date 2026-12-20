using System.Data;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace HQSCare.Infrastructure.Services;

internal static class PhotoUploadActualSizeReconciler
{
    internal static async Task<Result> ReconcileAsync(
        IDbContextFactory<ApplicationDbContext> dbContextFactory,
        Func<ApplicationDbContext, IDbContextTransaction, string, CancellationToken, Task<Result>> acquireAppLockAsync,
        string globalLockResource,
        Func<Guid, string> buildScopeLockResource,
        Guid reservationId,
        Guid leaseToken,
        long actualBytes,
        string sha256Hex,
        CancellationToken ct)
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

        // Preserve Global -> Task/Finding lock ordering.
        var globalLockResult = await acquireAppLockAsync(db, tx, globalLockResource, ct);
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

        var scopeLockResult = await acquireAppLockAsync(db, tx, buildScopeLockResource(reservation.TaskId), ct);
        if (scopeLockResult.IsFailure)
        {
            await tx.RollbackAsync(CancellationToken.None);
            return scopeLockResult;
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
}
