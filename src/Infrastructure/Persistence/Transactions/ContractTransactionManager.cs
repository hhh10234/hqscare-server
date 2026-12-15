using System.Data;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Infrastructure.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed class ContractTransactionManager(
    ApplicationDbContext context,
    DispatchDomainEventsInterceptor domainEvents) : IContractTransactionManager
{
    public async Task<Result<IContractTransactionScope>> BeginAsync(
        Guid outputContractId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (outputContractId == Guid.Empty)
        {
            throw new ArgumentException("A contract id is required.", nameof(outputContractId));
        }
        if (context.Database.CurrentTransaction is not null)
        {
            throw new InvalidOperationException("A contract transaction cannot be nested.");
        }

        var transaction = await context.Database.BeginTransactionAsync(ct);
        try
        {
            await using var command = context.Database.GetDbConnection().CreateCommand();
            command.Transaction = transaction.GetDbTransaction();
            command.CommandText = """
                DECLARE @result int;
                EXEC @result = sys.sp_getapplock
                    @Resource = @resource,
                    @LockMode = 'Exclusive',
                    @LockOwner = 'Transaction',
                    @LockTimeout = 5000;
                SELECT @result;
                """;
            var parameter = command.CreateParameter();
            parameter.ParameterName = "@resource";
            parameter.DbType = DbType.String;
            parameter.Size = 255;
            parameter.Value = $"OutputContract:{outputContractId:D}";
            command.Parameters.Add(parameter);
            var scalar = await command.ExecuteScalarAsync(ct);
            ct.ThrowIfCancellationRequested();
            if (scalar is not int result)
            {
                throw new InvalidOperationException("The contract lock did not return a status code.");
            }
            var lockResult = ContractLockResult.Classify(result, ct);
            if (lockResult.IsFailure)
            {
                await transaction.RollbackAsync(CancellationToken.None);
                await transaction.DisposeAsync();
                return Result.Failure<IContractTransactionScope>(lockResult.Error);
            }

            domainEvents.BeginContractTransaction();
            return Result.Success<IContractTransactionScope>(new ContractTransactionScope(transaction, domainEvents));
        }
        catch (Exception exception)
        {
            try
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }
            finally
            {
                await transaction.DisposeAsync();
            }
            // SqlClient can surface a canceled command as SqlException instead of cancellation.
            if (ct.IsCancellationRequested)
            {
                throw new OperationCanceledException("The contract lock request was canceled.", exception, ct);
            }
            throw;
        }
    }

    private sealed class ContractTransactionScope(
        IDbContextTransaction transaction,
        DispatchDomainEventsInterceptor domainEvents) : IContractTransactionScope
    {
        private bool _completed;
        private bool _disposed;

        public bool IsCommitted { get; private set; }

        public async Task CommitAsync(CancellationToken ct = default)
        {
            if (_completed)
            {
                throw new InvalidOperationException("The contract transaction has already completed.");
            }
            await transaction.CommitAsync(ct);
            IsCommitted = true;
            _completed = true;
            // Release the completed EF transaction before subscribers perform independent work.
            await transaction.DisposeAsync();
            _disposed = true;
            await domainEvents.CompleteContractTransactionAsync(CancellationToken.None);
        }

        public async Task RollbackAsync(CancellationToken ct = default)
        {
            if (_completed)
            {
                return;
            }
            domainEvents.DiscardContractTransaction();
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
            try
            {
                if (!_completed)
                {
                    await RollbackAsync(CancellationToken.None);
                }
            }
            finally
            {
                _disposed = true;
                await transaction.DisposeAsync();
            }
        }
    }
}
