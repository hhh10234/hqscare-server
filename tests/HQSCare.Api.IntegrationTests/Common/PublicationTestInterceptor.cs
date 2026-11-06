using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace HQSCare.Api.IntegrationTests.Common;

public class PublicationTestInterceptor : DbCommandInterceptor, IDbTransactionInterceptor
{
    public Func<DbCommand, Task>? OnPublisherBeforeGradesQueryAsync { get; set; }
    public Func<DbCommand, Task>? OnCorrectionUpdateExecutingAsync { get; set; }
    public Func<DbCommand, Task>? OnHarvestRecordsReadAsync { get; set; }
    public Func<DbCommand, Task>? OnUpdLockQueryExecutingAsync { get; set; }
    public Func<DbTransaction, Task>? OnTransactionCommittingAsync { get; set; }
    public List<string> ExecutedCommands { get; } = new();

    public void Reset()
    {
        OnPublisherBeforeGradesQueryAsync = null;
        OnCorrectionUpdateExecutingAsync = null;
        OnHarvestRecordsReadAsync = null;
        OnUpdLockQueryExecutingAsync = null;
        OnTransactionCommittingAsync = null;
        ExecutedCommands.Clear();
    }

    public override async ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command,
        CommandExecutedEventData eventData,
        DbDataReader result,
        CancellationToken cancellationToken = default)
    {
        if (command.CommandText.Contains("HarvestRecords", StringComparison.OrdinalIgnoreCase) &&
            !command.CommandText.Contains("HarvestGradeQuantities", StringComparison.OrdinalIgnoreCase) &&
            OnHarvestRecordsReadAsync != null)
        {
            await OnHarvestRecordsReadAsync(command);
        }

        return await base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
    }

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        lock (ExecutedCommands)
        {
            ExecutedCommands.Add($"Reader: {command.CommandText}");
        }

        if (command.CommandText.Contains("HarvestGradeQuantities", StringComparison.OrdinalIgnoreCase) &&
            command.CommandText.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) &&
            OnPublisherBeforeGradesQueryAsync != null)
        {
            await OnPublisherBeforeGradesQueryAsync(command);
        }

        if (command.CommandText.Contains("UPDLOCK", StringComparison.OrdinalIgnoreCase) &&
            OnUpdLockQueryExecutingAsync != null)
        {
            await OnUpdLockQueryExecutingAsync(command);
        }

        if (command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase) &&
            command.CommandText.Contains("HarvestRecords", StringComparison.OrdinalIgnoreCase) &&
            OnCorrectionUpdateExecutingAsync != null)
        {
            await OnCorrectionUpdateExecutingAsync(command);
        }

        return await base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        lock (ExecutedCommands)
        {
            ExecutedCommands.Add($"NonQuery: {command.CommandText}");
        }

        if (command.CommandText.Contains("UPDLOCK", StringComparison.OrdinalIgnoreCase) &&
            OnUpdLockQueryExecutingAsync != null)
        {
            await OnUpdLockQueryExecutingAsync(command);
        }

        if (command.CommandText.Contains("UPDATE", StringComparison.OrdinalIgnoreCase) &&
            command.CommandText.Contains("HarvestRecords", StringComparison.OrdinalIgnoreCase) &&
            OnCorrectionUpdateExecutingAsync != null)
        {
            await OnCorrectionUpdateExecutingAsync(command);
        }

        return await base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override async ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result,
        CancellationToken cancellationToken = default)
    {
        if (command.CommandText.Contains("UPDLOCK", StringComparison.OrdinalIgnoreCase) &&
            OnUpdLockQueryExecutingAsync != null)
        {
            await OnUpdLockQueryExecutingAsync(command);
        }

        return await base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
    }

    public virtual InterceptionResult<DbTransaction> TransactionStarting(
        DbConnection connection,
        TransactionStartingEventData eventData,
        InterceptionResult<DbTransaction> result) => result;

    public virtual ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
        DbConnection connection,
        TransactionStartingEventData eventData,
        InterceptionResult<DbTransaction> result,
        CancellationToken cancellationToken = default) => ValueTask.FromResult(result);

    public virtual DbTransaction TransactionStarted(
        DbConnection connection,
        TransactionEndEventData eventData,
        DbTransaction result) => result;

    public virtual ValueTask<DbTransaction> TransactionStartedAsync(
        DbConnection connection,
        TransactionEndEventData eventData,
        DbTransaction result,
        CancellationToken cancellationToken = default) => ValueTask.FromResult(result);

    public virtual InterceptionResult TransactionCommitting(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result) => result;

    public virtual async ValueTask<InterceptionResult> TransactionCommittingAsync(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        if (OnTransactionCommittingAsync != null)
        {
            await OnTransactionCommittingAsync(transaction);
        }

        return result;
    }

    public virtual void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) { }

    public virtual Task TransactionCommittedAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default) => Task.CompletedTask;

    public virtual InterceptionResult TransactionRollingBack(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result) => result;

    public virtual ValueTask<InterceptionResult> TransactionRollingBackAsync(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default) => ValueTask.FromResult(result);

    public virtual void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) { }

    public virtual Task TransactionRolledBackAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default) => Task.CompletedTask;

    public virtual void TransactionFailed(DbTransaction transaction, TransactionErrorEventData eventData) { }

    public virtual Task TransactionFailedAsync(
        DbTransaction transaction,
        TransactionErrorEventData eventData,
        CancellationToken cancellationToken = default) => Task.CompletedTask;
}
