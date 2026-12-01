using HQSCare.Domain.Entities;

namespace HQSCare.Infrastructure.BackgroundJobs;

public interface IStageReviewReminderStore
{
    Task<IReadOnlyList<StageReviewReminderCandidate>> GetCandidateBatchAsync(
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
