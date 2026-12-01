using HQSCare.Application.Common.Interfaces;

namespace HQSCare.Infrastructure.Services;

/// <summary>
/// Rotates the Worker Portal RestoreEpoch fence after database restore/point-in-time recovery,
/// closing active invitation generations, invalidating pre-restore credentials, and redacting PII copies.
/// </summary>
internal sealed class WorkerRestoreFenceCoordinator(
    IWorkerPiiRetentionStore store,
    TimeProvider timeProvider)
{
    public async Task<string> RotateRestoreEpochAndPurgeAsync(
        string newRestoreEpoch,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newRestoreEpoch);
        return await store.RotateRestoreEpochAndPurgePreRestoreAsync(newRestoreEpoch, timeProvider.GetUtcNow(), ct);
    }
}
