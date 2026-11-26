using HQSCare.Application.Common.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HQSCare.Infrastructure.Services;

internal sealed class Fe02NotificationWorker(IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<Fe02NotificationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var ownerId = Guid.NewGuid();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var dispatcher = scope.ServiceProvider.GetRequiredService<IFe02NotificationDispatcher>();
                var lease = await dispatcher.ClaimAsync(ownerId, stoppingToken);
                if (lease is not null)
                {
                    var outcome = await dispatcher.ProcessAsync(lease, stoppingToken);
                    if (outcome is not null && logger.IsEnabled(LogLevel.Information))
                    {
                        logger.LogInformation("FE02 notification batch committed. EventId {EventId}, Delivered {Delivered}, Skipped {Skipped}, Completed {Completed}, EventAgeMs {EventAgeMs}",
                            lease.EventId, outcome.Delivered, outcome.Skipped, outcome.Completed, outcome.OldestEventAge.TotalMilliseconds);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception exception)
            {
                logger.LogError(exception, "FE02 notification dispatch failed; durable intent remains available for lease recovery.");
            }
            await Task.Delay(TimeSpan.FromSeconds(1), clock, stoppingToken);
        }
    }
}
