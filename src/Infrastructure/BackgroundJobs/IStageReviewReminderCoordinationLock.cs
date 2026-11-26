namespace HQSCare.Infrastructure.BackgroundJobs;

public interface IStageReviewReminderCoordinationLock
{
    ValueTask<CoordinationLockLease> TryAcquireAsync(CancellationToken cancellationToken);
}
