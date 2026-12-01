namespace HQSCare.Infrastructure.BackgroundJobs;

public interface ICareDueReminderCoordinationLock
{
    ValueTask<CoordinationLockLease> TryAcquireAsync(CancellationToken cancellationToken);
}
