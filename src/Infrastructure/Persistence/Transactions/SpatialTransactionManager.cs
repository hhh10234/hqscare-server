using System.Data;
using System.Globalization;
using HQSCare.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore.Storage;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed class SpatialTransactionManager(ApplicationDbContext context) : ISpatialTransactionManager
{
    private const int LockTimeoutMilliseconds = 5000;

    public async Task<ISpatialTransactionScope> BeginSpatialTransactionAsync(Guid orchardId, CancellationToken ct = default)
    {
        var transaction = await context.Database.BeginTransactionAsync(ct);

        try
        {
            var isAcquired = await AcquireAppLockAsync(transaction, $"Orchard_Spatial_{orchardId:N}", ct);
            if (!isAcquired)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                await transaction.DisposeAsync();
                return new SpatialTransactionScope(context, transaction, isAcquired: false);
            }

            var scope = new SpatialTransactionScope(context, transaction, isAcquired: true);
            context.ActiveSpatialTransaction = scope;
            return scope;
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            await transaction.DisposeAsync();
            throw;
        }
    }

    internal static async Task<bool> AcquireAppLockAsync(
        IDbContextTransaction transaction,
        string resource,
        CancellationToken ct)
    {
        var dbTransaction = transaction.GetDbTransaction();
        var connection = dbTransaction.Connection;
        if (connection == null)
        {
            return false;
        }

        await using var command = connection.CreateCommand();
        command.Transaction = dbTransaction;
        command.CommandText = "sp_getapplock";
        command.CommandType = CommandType.StoredProcedure;
        command.CommandTimeout = 10;

        var resourceParam = command.CreateParameter();
        resourceParam.ParameterName = "@Resource";
        resourceParam.Value = resource;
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
        lockTimeoutParam.Value = LockTimeoutMilliseconds;
        command.Parameters.Add(lockTimeoutParam);

        var returnParam = command.CreateParameter();
        returnParam.ParameterName = "@ReturnValue";
        returnParam.Direction = ParameterDirection.ReturnValue;
        command.Parameters.Add(returnParam);

        await command.ExecuteNonQueryAsync(ct);

        var result = Convert.ToInt32(returnParam.Value, CultureInfo.InvariantCulture);
        return result >= 0;
    }

    private sealed class SpatialTransactionScope(
        ApplicationDbContext context,
        IDbContextTransaction transaction,
        bool isAcquired) : ISpatialTransactionScope
    {
        private bool _completed;
        private bool _disposed;

        public bool IsAcquired => isAcquired;

        public async Task CommitAsync(CancellationToken ct = default)
        {
            if (_completed || !isAcquired)
            {
                return;
            }

            await transaction.CommitAsync(ct);
            _completed = true;
        }

        public async Task RollbackAsync(CancellationToken ct = default)
        {
            if (_completed || !isAcquired)
            {
                return;
            }

            try
            {
                await transaction.RollbackAsync(ct);
            }
            finally
            {
                _completed = true;
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (ReferenceEquals(context.ActiveSpatialTransaction, this))
            {
                context.ActiveSpatialTransaction = null;
            }

            if (!_completed && isAcquired)
            {
                try
                {
                    await transaction.RollbackAsync(CancellationToken.None);
                }
                catch
                {
                    // Suppress exceptions during disposal rollback
                }
            }

            await transaction.DisposeAsync();
        }
    }
}
