using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace HQSCare.Api.IntegrationTests.Common;

public sealed class SupplementaryPrelockBarrier : DbTransactionInterceptor
{
    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _arrivals;
    public bool Enabled { get; set; }
    public int Arrivals => Volatile.Read(ref _arrivals);
    public void Release() => _release.TrySetResult();

    public override async ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection,
        TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
    {
        if (Enabled)
        {
            if (Interlocked.Increment(ref _arrivals) == 2) { _release.TrySetResult(); }
            await _release.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
        }
        return result;
    }
}
