using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace HQSCare.Api.IntegrationTests.Common;

public sealed class CommitmentResolutionBarrier : DbCommandInterceptor
{
    private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _arrivals;
    public bool Enabled { get; set; }
    public int Arrivals => Volatile.Read(ref _arrivals);
    public void Release() => _release.TrySetResult();

    public override async ValueTask<DbDataReader> ReaderExecutedAsync(DbCommand command, CommandExecutedEventData eventData,
        DbDataReader result, CancellationToken cancellationToken = default)
    {
        if (Enabled && command.CommandText.Contains("FROM [SupplyRequestItems]", StringComparison.Ordinal) &&
            command.CommandText.Contains("[OutputContractId]", StringComparison.Ordinal) && command.Transaction is null)
        {
            if (Interlocked.Increment(ref _arrivals) == 2)
            {
                _release.TrySetResult();
            }
            await _release.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
        }
        return result;
    }
}
