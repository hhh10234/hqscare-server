using HQSCare.Domain.Entities;

namespace HQSCare.Infrastructure.BackgroundJobs;

public interface ICareDueReminderStore
{
    Task<IReadOnlyList<CareDueReminderCandidate>> GetCandidateBatchAsync(
        Guid lastProcessedId,
        int batchSize,
        CancellationToken cancellationToken);

    Task<bool> ExistsByDeduplicationKeyAsync(
        string deduplicationKey,
        CancellationToken cancellationToken);

    Task<NotificationPersistenceOutcome> SaveNotificationAsync(
        Notification notification,
        CancellationToken cancellationToken);
}
