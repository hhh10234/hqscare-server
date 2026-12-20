using System.Data;
using System.Globalization;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace HQSCare.Infrastructure.Services;

internal static class SqlServerAppLockHelper
{
    public static async Task<Result> AcquireAsync(
        ApplicationDbContext db,
        IDbContextTransaction tx,
        string resourceName,
        int appLockTimeoutMs,
        TimeProvider timeProvider,
        ILogger logger,
        CancellationToken ct)
    {
        var dbTransaction = tx.GetDbTransaction();
        var connection = dbTransaction.Connection;
        if (connection is null)
        {
            return Result.Failure(StorageErrors.LockFailed);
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
        lockTimeoutParam.Value = appLockTimeoutMs;
        command.Parameters.Add(lockTimeoutParam);

        var returnParam = command.CreateParameter();
        returnParam.ParameterName = "@ReturnValue";
        returnParam.Direction = ParameterDirection.ReturnValue;
        returnParam.DbType = DbType.Int32;
        command.Parameters.Add(returnParam);

        var relationalConnection = db.GetService<IRelationalConnection>();
        var commandLogger = db.GetService<IRelationalCommandDiagnosticsLogger>();
        var commandId = Guid.NewGuid();
        var startTime = timeProvider.GetUtcNow();

        var interceptionResult = await commandLogger.CommandNonQueryExecutingAsync(
            relationalConnection,
            command,
            command.CommandText,
            db,
            commandId,
            relationalConnection.ConnectionId,
            startTime,
            CommandSource.ExecuteSqlRaw,
            ct);

        var affectedRows = interceptionResult.HasResult
            ? interceptionResult.Result
            : await command.ExecuteNonQueryAsync(ct);

        var duration = timeProvider.GetUtcNow() - startTime;
        await commandLogger.CommandNonQueryExecutedAsync(
            relationalConnection,
            command,
            command.CommandText,
            db,
            commandId,
            relationalConnection.ConnectionId,
            affectedRows,
            startTime,
            duration,
            CommandSource.ExecuteSqlRaw,
            ct);

        if (returnParam.Value is null or DBNull)
        {
            return Result.Failure(StorageErrors.LockFailed);
        }

        var returnCode = Convert.ToInt32(returnParam.Value, CultureInfo.InvariantCulture);
        if (returnCode >= 0)
        {
            return Result.Success();
        }

        if (logger.IsEnabled(LogLevel.Warning))
        {
            logger.LogWarning("sp_getapplock returned failure code {ReturnCode} for resource {ResourceName}.", returnCode, resourceName);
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
