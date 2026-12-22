using System.Data;
using System.Globalization;
using HQSCare.Application.Features.CareTasks.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace HQSCare.Infrastructure.Persistence;

internal sealed class CareTaskPhotoCompletionSave(
    ApplicationDbContext context,
    UnitOfWorkConflictResolver conflicts,
    TimeProvider? timeProvider)
{
    private const int TaskCompletionAppLockTimeoutMs = 5000;

    internal async Task<Result> ExecuteAsync(
        CareTaskPhotoCompletionContext completionContext,
        CancellationToken ct)
    {
        var taskId = completionContext.TaskId;
        var ownerId = completionContext.OwnerId;
        var photoIds = completionContext.PhotoAttachmentIds.Distinct().ToList();
        completionContext.Clear();

        if (context.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException(
                "Care task completion atomic CAS requires an isolated transaction, but an existing transaction was detected.");
        }

        if (System.Transactions.Transaction.Current is not null)
        {
            throw new InvalidOperationException(
                "Care task completion atomic CAS requires an isolated transaction, but an ambient TransactionScope was detected.");
        }

        await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        try
        {
            var lockResult = await AcquireTaskPhotoUploadAndSecurityLocksAsync(tx, taskId, ct);
            if (lockResult.IsFailure)
            {
                await UnitOfWorkTransactionCleanup.TryRollbackAsync(tx);
                return lockResult;
            }

            await context.SaveChangesAsync(ct);

            var now = (timeProvider ?? TimeProvider.System).GetUtcNow();
            var affected = await context.TaskPhotoUploadReservations
                .Where(r => r.TaskId == taskId
                    && r.ActorType == ActorType.User
                    && r.WorkerSessionId == null
                    && r.CurrentUserOwnerId == ownerId
                    && r.AttachmentId.HasValue
                    && photoIds.Contains(r.AttachmentId.Value)
                    && r.Status == UploadReservationStatus.Committed
                    && r.ChargeState == ChargeAccountingState.Allocated
                    && r.PurgeClaimedAt == null)
                .ExecuteUpdateAsync(
                    s => s
                        .SetProperty(r => r.Status, UploadReservationStatus.Referenced)
                        .SetProperty(r => r.ReferencedAt, (DateTimeOffset?)now),
                    ct);

            if (affected != photoIds.Count)
            {
                await UnitOfWorkTransactionCleanup.TryRollbackAsync(tx);
                return Result.Failure(CareTaskErrors.PhotoAttachment.InvalidAttachment);
            }

            await tx.CommitAsync(ct);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            await UnitOfWorkTransactionCleanup.TryRollbackAsync(tx);
            return Result.Failure(CommonErrors.ConcurrencyConflict);
        }
        catch (DbUpdateException ex) when (UnitOfWorkConflictResolver.IsUniqueConstraintViolation(ex))
        {
            await UnitOfWorkTransactionCleanup.TryRollbackAsync(tx);
            return Result.Failure(await conflicts.ResolveUniqueConflictAsync(ex, ct));
        }
        catch
        {
            await UnitOfWorkTransactionCleanup.TryRollbackAsync(tx);
            throw;
        }
    }

    private static async Task<Result> AcquireTaskPhotoUploadAndSecurityLocksAsync(
        IDbContextTransaction tx,
        Guid taskId,
        CancellationToken ct)
    {
        var uploadLock = await AcquireAppLockAsync(tx, $"CareTask_PhotoUpload_{taskId:N}", ct);
        if (uploadLock.IsFailure)
        {
            return uploadLock;
        }

        var workerPortalUploadLock = await AcquireAppLockAsync(tx, $"HQSCare:CareTask_PhotoUpload_{taskId:N}", ct);
        if (workerPortalUploadLock.IsFailure)
        {
            return workerPortalUploadLock;
        }

        return await AcquireAppLockAsync(tx, $"HQSCare:CareTask_Security_{taskId:N}", ct);
    }

    private static async Task<Result> AcquireAppLockAsync(
        IDbContextTransaction tx,
        string resourceName,
        CancellationToken ct)
    {
        var dbTransaction = tx.GetDbTransaction();
        var connection = dbTransaction.Connection;
        if (connection is null)
        {
            return Result.Failure(StorageErrors.LockFailed);
        }

        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync(ct);
        }

        await using var command = connection.CreateCommand();
        command.Transaction = dbTransaction;
        command.CommandText = "sp_getapplock";
        command.CommandType = CommandType.StoredProcedure;
        command.CommandTimeout = 10;

        var resourceParam = command.CreateParameter();
        resourceParam.ParameterName = "@Resource";
        resourceParam.Value = resourceName;
        command.Parameters.Add(resourceParam);

        var lockModeParam = command.CreateParameter();
        lockModeParam.ParameterName = "@LockMode";
        lockModeParam.Value = "Exclusive";
        command.Parameters.Add(lockModeParam);

        var lockOwnerParam = command.CreateParameter();
        lockOwnerParam.ParameterName = "@LockOwner";
        lockOwnerParam.Value = "Transaction";
        command.Parameters.Add(lockOwnerParam);

        var lockTimeoutParam = command.CreateParameter();
        lockTimeoutParam.ParameterName = "@LockTimeout";
        lockTimeoutParam.Value = TaskCompletionAppLockTimeoutMs;
        command.Parameters.Add(lockTimeoutParam);

        var returnParam = command.CreateParameter();
        returnParam.ParameterName = "@ReturnValue";
        returnParam.Direction = ParameterDirection.ReturnValue;
        returnParam.DbType = DbType.Int32;
        command.Parameters.Add(returnParam);

        await command.ExecuteNonQueryAsync(ct);

        if (returnParam.Value is null or DBNull)
        {
            return Result.Failure(StorageErrors.LockFailed);
        }

        var returnCode = Convert.ToInt32(returnParam.Value, CultureInfo.InvariantCulture);
        if (returnCode >= 0)
        {
            return Result.Success();
        }

        return returnCode switch
        {
            -1 => Result.Failure(StorageErrors.LockTimeout),
            -2 => Result.Failure(StorageErrors.LockCancelled),
            -3 => Result.Failure(CommonErrors.ConcurrencyConflict),
            _ => Result.Failure(StorageErrors.LockFailed)
        };
    }
}
