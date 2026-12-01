namespace HQSCare.Infrastructure.BackgroundJobs;

public interface ICareDueReminderCycleExecutor
{
    Task<ReminderCycleResult> ExecuteCycleAsync(
        Guid lastProcessedId,
        CancellationToken stoppingToken);
}
