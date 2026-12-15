using System.Data;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace HQSCare.Infrastructure.Services;

internal static class PhotoUploadAttemptResolver
{
    internal static async Task<Result<UploadAttemptResolution>> ResolveAsync(
        IDbContextFactory<ApplicationDbContext> factory,
        Func<ApplicationDbContext, IDbContextTransaction, string, CancellationToken, Task<Result>> acquireLockAsync,
        string scopeLock,
        Guid scopeId,
        Guid ownerId,
        Guid attemptKey,
        string? idempotencyKey,
        CancellationToken ct)
    {
        if (scopeId == Guid.Empty || ownerId == Guid.Empty || attemptKey == Guid.Empty ||
            !string.IsNullOrWhiteSpace(idempotencyKey) &&
                idempotencyKey.Trim().Length > TaskPhotoUploadReservation.MaxIdempotencyKeyLength)
        {
            return Result.Failure<UploadAttemptResolution>(CareTaskErrors.PhotoAttachment.InvalidAttachment);
        }

        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var acquired = await acquireLockAsync(db, transaction, scopeLock, ct);
        if (acquired.IsFailure)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return Result.Failure<UploadAttemptResolution>(acquired.Error);
        }

        var existing = await db.TaskPhotoUploadReservations.AsNoTracking().FirstOrDefaultAsync(
            reservation => reservation.TaskId == scopeId && reservation.ActorType == ActorType.User
                && reservation.WorkerSessionId == null && reservation.CurrentUserOwnerId == ownerId
                && reservation.AttemptKey == attemptKey, ct);

        await transaction.CommitAsync(ct);

        return Result.Success(existing is null
            ? new UploadAttemptResolution(false, null, null, null, null)
            : new UploadAttemptResolution(true, existing.Id, existing.LeaseToken, existing.Status, existing.AttachmentId));
    }
}
