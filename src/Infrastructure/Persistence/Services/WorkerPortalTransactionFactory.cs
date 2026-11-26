using System.Data;
using System.Globalization;
using HQSCare.Application.Common.Interfaces;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace HQSCare.Infrastructure.Persistence.Services;

/// <summary>
/// Opens SQL Server ReadCommitted transactions and acquires transaction-scoped sp_getapplock locks.
/// </summary>
internal sealed class WorkerPortalTransactionFactory(ApplicationDbContext context) : IWorkerPortalTransactionFactory
{
    public async Task<IWorkerPortalTransactionSession> BeginTransactionAsync(CancellationToken ct = default)
    {
        var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        return new WorkerPortalTransactionSession(context, transaction);
    }

    private sealed class WorkerPortalTransactionSession(
        ApplicationDbContext context,
        IDbContextTransaction transaction) : IWorkerPortalTransactionSession
    {
        private bool _completed;

        public bool IsTransportConnected =>
            context.Database.GetDbConnection() is SqlConnection sqlConnection
            && sqlConnection.State == ConnectionState.Open;

        public async Task<int> AcquireAppLockAsync(
            string resourceName,
            int timeoutMilliseconds,
            CancellationToken ct = default)
        {
            var connection = (SqlConnection)context.Database.GetDbConnection();
            if (connection.State != ConnectionState.Open)
            {
                await connection.OpenAsync(ct);
            }

            await using var command = connection.CreateCommand();
            command.Transaction = (SqlTransaction)transaction.GetDbTransaction();
            command.CommandType = CommandType.StoredProcedure;
            command.CommandText = "sp_getapplock";

            command.Parameters.Add(new SqlParameter("@Resource", SqlDbType.NVarChar, 255) { Value = resourceName });
            command.Parameters.Add(new SqlParameter("@LockMode", SqlDbType.VarChar, 32) { Value = "Exclusive" });
            command.Parameters.Add(new SqlParameter("@LockOwner", SqlDbType.VarChar, 32) { Value = "Transaction" });
            command.Parameters.Add(new SqlParameter("@LockTimeout", SqlDbType.Int) { Value = timeoutMilliseconds });

            var returnParam = new SqlParameter("@RETURN_VALUE", SqlDbType.Int)
            {
                Direction = ParameterDirection.ReturnValue,
            };
            command.Parameters.Add(returnParam);

            await command.ExecuteNonQueryAsync(ct);
            return Convert.ToInt32(returnParam.Value, CultureInfo.InvariantCulture);
        }

        public async Task CommitAsync(CancellationToken ct = default)
        {
            if (_completed)
            {
                return;
            }

            await transaction.CommitAsync(ct);
            _completed = true;
        }

        public async Task RollbackAsync(CancellationToken ct = default)
        {
            if (_completed)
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
            await transaction.DisposeAsync();
        }
    }
}
