namespace HQSCare.Application.Common.Interfaces;

public interface IAuditIpRetentionStore
{
    Task<int> ClearExpiredBatchAsync(DateTimeOffset cutoffUtc, CancellationToken ct);

    Task<bool> HasExpiredAsync(DateTimeOffset cutoffUtc, CancellationToken ct);
}
