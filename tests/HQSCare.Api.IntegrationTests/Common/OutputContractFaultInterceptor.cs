using System.Data.Common;
using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace HQSCare.Api.IntegrationTests.Common;

public sealed class OutputContractFaultInterceptor : DbCommandInterceptor, IDbTransactionInterceptor
{
    private int _arrivals;
    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool FailClaimPersistence { get; set; }
    public string? FailClaimTable { get; set; }
    public Func<Task>? BeforeContractInsert { get; set; }
    public bool FailSupplementaryBeforeCommit { get; set; }
    public bool FailAllocationBeforeCommit { get; set; }
    public bool FailCommitmentBeforeCommit { get; set; }
    public bool FailBeforeCommit { get; set; }
    public bool FailSupplyRequestBeforeCommit { get; set; }
    public bool BarrierEnabled { get; set; }
    public int Arrivals => Volatile.Read(ref _arrivals);
    public void Release() => _release.TrySetResult();

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        if (FailClaimTable is not null && command.CommandText.Contains("INSERT INTO [" + FailClaimTable + "]", StringComparison.Ordinal))
        { throw new InvalidOperationException("Injected targeted commercial claim persistence failure."); }
        if (FailClaimPersistence && (command.CommandText.Contains("INSERT INTO [Attachments]", StringComparison.Ordinal) ||
            command.CommandText.Contains("INSERT INTO [ChangeHistories]", StringComparison.Ordinal)))
        { throw new InvalidOperationException("Injected commercial claim persistence failure."); }
        if (BeforeContractInsert is not null && command.CommandText.Contains("INSERT INTO [OutputContracts]", StringComparison.Ordinal))
        { await BeforeContractInsert(); }
        if (BarrierEnabled && command.CommandText.Contains("INSERT INTO [OutputContracts]", StringComparison.Ordinal))
        {
            if (Interlocked.Increment(ref _arrivals) == 2)
            {
                _release.TrySetResult();
            }
            await _release.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
        }
        return result;
    }

    public ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
        TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        if (FailSupplementaryBeforeCommit && eventData.Context!.ChangeTracker.Entries<SupplementaryRequest>().Any())
        {
            throw new InvalidOperationException("Injected supplementary request precommit failure.");
        }
        if (FailAllocationBeforeCommit && eventData.Context!.ChangeTracker.Entries<ContractAllocation>().Any())
        {
            throw new InvalidOperationException("Injected allocation precommit failure.");
        }
        if (FailCommitmentBeforeCommit && eventData.Context!.ChangeTracker.Entries<OutputCommitment>().Any())
        {
            throw new InvalidOperationException("Injected commitment precommit failure.");
        }
        if (FailSupplyRequestBeforeCommit && eventData.Context!.ChangeTracker.Entries<OrchardSupplyRequest>()
            .Any(e => e.Entity.Status == HQSCare.Domain.Enums.SupplyRequestStatus.Published))
        {
            throw new InvalidOperationException("Injected supply request precommit failure.");
        }
        if (FailBeforeCommit && eventData.Context!.ChangeTracker.Entries<OutputContract>().Any(e => e.State == EntityState.Added))
        {
            throw new InvalidOperationException("Injected output contract precommit failure.");
        }
        return ValueTask.FromResult(result);
    }
}
