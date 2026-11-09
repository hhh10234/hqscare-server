using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace HQSCare.Api.IntegrationTests.Common;

public class PlantInformationTestInterceptor : DbCommandInterceptor
{
    public Func<DbCommand, Task>? OnBeforeUpdateAsync { get; set; }
    public Func<DbCommand, Task>? OnBeforeAuditInsertAsync { get; set; }
    public bool SimulateAuditFailure { get; set; }
    public bool PlantUpdateCompleted { get; set; }
    public bool AuditInsertCompleted { get; set; }
    public bool AtLeastOneWriteCompleted => PlantUpdateCompleted || AuditInsertCompleted;
    public bool FaultTriggeredBeforeCommit { get; set; }
    public bool AuditInsertFaultTriggered => FaultTriggeredBeforeCommit;
    public string? FirstCompletedWrite { get; private set; }
    public string? FaultSeamLocation { get; private set; }
    public List<string> ExecutedCommands { get; } = new();
    public List<string> CompletedCommands { get; } = new();

    public void Reset()
    {
        OnBeforeUpdateAsync = null;
        OnBeforeAuditInsertAsync = null;
        SimulateAuditFailure = false;
        PlantUpdateCompleted = false;
        AuditInsertCompleted = false;
        FaultTriggeredBeforeCommit = false;
        FirstCompletedWrite = null;
        FaultSeamLocation = null;
        lock (ExecutedCommands)
        {
            ExecutedCommands.Clear();
        }
        lock (CompletedCommands)
        {
            CompletedCommands.Clear();
        }
    }

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        await InterceptExecutingAsync(command);
        return await base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        await InterceptExecutingAsync(command);
        return await base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override ValueTask<DbDataReader> ReaderExecutedAsync(
        DbCommand command,
        CommandExecutedEventData eventData,
        DbDataReader result,
        CancellationToken cancellationToken = default)
    {
        RecordCommandExecuted(command);
        return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
    }

    public override ValueTask<int> NonQueryExecutedAsync(
        DbCommand command,
        CommandExecutedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        RecordCommandExecuted(command);
        return base.NonQueryExecutedAsync(command, eventData, result, cancellationToken);
    }

    public override DbDataReader ReaderExecuted(
        DbCommand command,
        CommandExecutedEventData eventData,
        DbDataReader result)
    {
        RecordCommandExecuted(command);
        return base.ReaderExecuted(command, eventData, result);
    }

    public override int NonQueryExecuted(
        DbCommand command,
        CommandExecutedEventData eventData,
        int result)
    {
        RecordCommandExecuted(command);
        return base.NonQueryExecuted(command, eventData, result);
    }

    private async Task InterceptExecutingAsync(DbCommand command)
    {
        lock (ExecutedCommands)
        {
            ExecutedCommands.Add(command.CommandText);
        }

        var text = command.CommandText;
        var isPlantUpdate = text.Contains("Plants", StringComparison.OrdinalIgnoreCase) &&
                            text.Contains("UPDATE", StringComparison.OrdinalIgnoreCase);

        var isAuditInsert = text.Contains("ChangeHistories", StringComparison.OrdinalIgnoreCase) &&
                            text.Contains("INSERT", StringComparison.OrdinalIgnoreCase);

        if (isPlantUpdate && OnBeforeUpdateAsync != null)
        {
            await OnBeforeUpdateAsync(command);
        }

        if (isAuditInsert && OnBeforeAuditInsertAsync != null)
        {
            await OnBeforeAuditInsertAsync(command);
        }
    }

    private void RecordCommandExecuted(DbCommand command)
    {
        lock (CompletedCommands)
        {
            CompletedCommands.Add(command.CommandText);
        }

        var text = command.CommandText;
        if (text.Contains("Plants", StringComparison.OrdinalIgnoreCase) &&
            text.Contains("UPDATE", StringComparison.OrdinalIgnoreCase))
        {
            PlantUpdateCompleted = true;
            FirstCompletedWrite ??= "Plants UPDATE";
        }

        if (text.Contains("ChangeHistories", StringComparison.OrdinalIgnoreCase) &&
            text.Contains("INSERT", StringComparison.OrdinalIgnoreCase))
        {
            AuditInsertCompleted = true;
            FirstCompletedWrite ??= "ChangeHistories INSERT";
        }
    }

    public void TriggerFaultIfPending(string seamLocation)
    {
        if (SimulateAuditFailure && AtLeastOneWriteCompleted && !FaultTriggeredBeforeCommit)
        {
            FaultTriggeredBeforeCommit = true;
            FaultSeamLocation = seamLocation;
            throw new InvalidOperationException(
                $"Simulated transaction failure at {seamLocation} after {FirstCompletedWrite} completed in DB.");
        }
    }
}

public class PlantInformationTransactionInterceptor(PlantInformationTestInterceptor commandInterceptor) : DbTransactionInterceptor
{
    public bool CommittingInvoked { get; private set; }
    public bool RolledBackInvoked { get; private set; }
    public bool FailedInvoked { get; private set; }
    public DbTransaction? ActiveTransaction { get; private set; }

    public void Reset()
    {
        CommittingInvoked = false;
        RolledBackInvoked = false;
        FailedInvoked = false;
        ActiveTransaction = null;
    }

    public override ValueTask<InterceptionResult> TransactionCommittingAsync(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        ActiveTransaction = transaction;
        CommittingInvoked = true;
        commandInterceptor.TriggerFaultIfPending("TransactionCommittingAsync");
        return base.TransactionCommittingAsync(transaction, eventData, result, cancellationToken);
    }

    public override InterceptionResult TransactionCommitting(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result)
    {
        ActiveTransaction = transaction;
        CommittingInvoked = true;
        commandInterceptor.TriggerFaultIfPending("TransactionCommitting");
        return base.TransactionCommitting(transaction, eventData, result);
    }

    public override ValueTask<InterceptionResult> TransactionRollingBackAsync(
        DbTransaction transaction,
        TransactionEventData eventData,
        InterceptionResult result,
        CancellationToken cancellationToken = default)
    {
        RolledBackInvoked = true;
        return base.TransactionRollingBackAsync(transaction, eventData, result, cancellationToken);
    }

    public override void TransactionRolledBack(
        DbTransaction transaction,
        TransactionEndEventData eventData)
    {
        RolledBackInvoked = true;
        base.TransactionRolledBack(transaction, eventData);
    }

    public override Task TransactionRolledBackAsync(
        DbTransaction transaction,
        TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        RolledBackInvoked = true;
        return base.TransactionRolledBackAsync(transaction, eventData, cancellationToken);
    }

    public override void TransactionFailed(
        DbTransaction transaction,
        TransactionErrorEventData eventData)
    {
        FailedInvoked = true;
        base.TransactionFailed(transaction, eventData);
    }

    public override Task TransactionFailedAsync(
        DbTransaction transaction,
        TransactionErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        FailedInvoked = true;
        return base.TransactionFailedAsync(transaction, eventData, cancellationToken);
    }
}
