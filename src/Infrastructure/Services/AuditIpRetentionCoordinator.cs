using HQSCare.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;

namespace HQSCare.Infrastructure.Services;

public sealed class AuditIpRetentionCoordinator(
    IAuditIpRetentionStore store,
    TimeProvider timeProvider,
    ILogger<AuditIpRetentionCoordinator> logger)
{
    private static readonly TimeSpan _retentionAge = TimeSpan.FromDays(30);
    private static readonly TimeSpan _startupBudget = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan _periodicBudget = TimeSpan.FromSeconds(30);
    private const int _periodicBatchLimit = 20;

    public async Task EnsureStartupAsync(CancellationToken ct)
    {
        var drained = await RunCycleAsync(isStartup: true, ct);
        if (!drained)
        {
            throw new InvalidOperationException("Audit IP retention startup backlog remains.");
        }
    }

    public Task<bool> RunPeriodicAsync(CancellationToken ct)
        => RunCycleAsync(isStartup: false, ct);

    private async Task<bool> RunCycleAsync(bool isStartup, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var started = timeProvider.GetTimestamp();
        var budget = isStartup ? _startupBudget : _periodicBudget;
        using var deadline = new CancellationTokenSource(budget, timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, deadline.Token);
        var cycleToken = linked.Token;
        long affected = 0;
        var batches = 0;

        try
        {
            while (true)
            {
                cycleToken.ThrowIfCancellationRequested();
                var cutoff = timeProvider.GetUtcNow().Subtract(_retentionAge);
                affected += await store.ClearExpiredBatchAsync(cutoff, cycleToken);
                batches++;

                // A short or zero update can mean another node won the same batch, not an empty backlog.
                cutoff = timeProvider.GetUtcNow().Subtract(_retentionAge);
                var backlog = await store.HasExpiredAsync(cutoff, cycleToken);
                cycleToken.ThrowIfCancellationRequested();
                if (!backlog || (!isStartup && batches >= _periodicBatchLimit))
                {
                    if (logger.IsEnabled(LogLevel.Information))
                    {
                        logger.LogInformation(
                            "Audit IP retention cycle completed. Startup {Startup}, Count {Count}, Batches {Batches}, DurationMs {DurationMs}, Cutoff {Cutoff}, Backlog {Backlog}",
                            isStartup, affected, batches, timeProvider.GetElapsedTime(started).TotalMilliseconds, cutoff, backlog);
                    }
                    return !backlog;
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException) when (deadline.IsCancellationRequested)
        {
            throw new TimeoutException("Audit IP retention maintenance exceeded its time budget.");
        }
        catch (Exception) when (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException(ct);
        }
        catch (Exception)
        {
            // Do not propagate provider messages/inner exceptions into the host's fatal log.
            throw new InvalidOperationException("Audit IP retention maintenance failed.");
        }
    }
}
