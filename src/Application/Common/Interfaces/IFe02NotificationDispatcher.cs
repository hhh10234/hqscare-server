namespace HQSCare.Application.Common.Interfaces;

public sealed record Fe02NotificationLease(Guid EventId, Guid OwnerId, long Generation);
public sealed record Fe02NotificationBatchResult(int Delivered, int Skipped, bool Completed, TimeSpan OldestEventAge);

public interface IFe02NotificationDispatcher
{
    Task<Fe02NotificationLease?> ClaimAsync(Guid ownerId, CancellationToken ct);
    Task<Fe02NotificationBatchResult?> ProcessAsync(Fe02NotificationLease lease, CancellationToken ct);
}
