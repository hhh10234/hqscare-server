namespace HQSCare.Infrastructure.BackgroundJobs;

public interface IStageReviewReminderCycleExecutor
{
    Task<ReminderCycleResult> ExecuteCycleAsync(
        Guid lastProcessedId,
        CancellationToken stoppingToken);
}
