using HQSCare.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;

namespace HQSCare.Infrastructure.Services;

/// <summary>
/// Periodic coordinator enforcing 5-minute WorkerJoin intent redaction and 7-day post-terminal
/// WorkerRejoinRequest PII redaction without touching Worker master records or logging PII.
/// </summary>
internal sealed class WorkerPiiRetentionCoordinator(
    IWorkerPiiRetentionStore store,
    TimeProvider timeProvider,
    ILogger<WorkerPiiRetentionCoordinator> logger)
{
    public async Task RunPeriodicAsync(CancellationToken ct = default)
    {
        var utcNow = timeProvider.GetUtcNow();

        var redactedJoinIntents = 0;
        while (!ct.IsCancellationRequested)
        {
            var batchCount = await store.RedactExpiredJoinIntentsBatchAsync(utcNow, ct);
            redactedJoinIntents += batchCount;
            if (batchCount == 0)
            {
                break;
            }
        }

        var redactedRecoveryCopies = 0;
        while (!ct.IsCancellationRequested)
        {
            var batchCount = await store.RedactExpiredRecoveryCopiesBatchAsync(utcNow, ct);
            redactedRecoveryCopies += batchCount;
            if (batchCount == 0)
            {
                break;
            }
        }

        if ((redactedJoinIntents > 0 || redactedRecoveryCopies > 0)
            && logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation(
                "Worker portal PII retention redacted {JoinIntentCount} join intent records and {RecoveryCopyCount} rejoin PII records.",
                redactedJoinIntents,
                redactedRecoveryCopies);
        }
    }
}
