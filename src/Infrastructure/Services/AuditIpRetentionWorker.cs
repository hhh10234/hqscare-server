using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HQSCare.Infrastructure.Services;

public sealed class AuditIpRetentionWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IHostApplicationLifetime applicationLifetime,
    ILogger<AuditIpRetentionWorker> logger)
    : BackgroundService
{
    private static readonly TimeSpan _interval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (IsDocumentGenerationRun())
        {
            return;
        }

        DateTimeOffset? lastSuccess = null;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                bool drained;
                await using (var scope = scopeFactory.CreateAsyncScope())
                {
                    var coordinator = scope.ServiceProvider.GetRequiredService<AuditIpRetentionCoordinator>();
                    drained = await coordinator.RunPeriodicAsync(stoppingToken);
                }

                stoppingToken.ThrowIfCancellationRequested();
                if (!drained)
                {
                    logger.LogError(
                        "Audit IP retention backlog remains. Stopping application. LastSuccess {LastSuccess}, Backlog {Backlog}",
                        lastSuccess, true);
                    applicationLifetime.StopApplication();
                    return;
                }

                lastSuccess = timeProvider.GetUtcNow();
                if (logger.IsEnabled(LogLevel.Information))
                {
                    logger.LogInformation(
                        "Audit IP retention heartbeat. LastSuccess {LastSuccess}, Backlog {Backlog}", lastSuccess, false);
                }
                await Task.Delay(_interval, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception)
            {
                // Provider exceptions can contain SQL or data; log only the maintenance status.
                logger.LogError(
                    "Audit IP retention maintenance failed. Stopping application. LastSuccess {LastSuccess}", lastSuccess);
                applicationLifetime.StopApplication();
                return;
            }
        }
    }

    private static bool IsDocumentGenerationRun()
        => AppDomain.CurrentDomain.FriendlyName.Contains("getdocument", StringComparison.OrdinalIgnoreCase)
            || Environment.GetCommandLineArgs().Any(arg => arg.Contains("getdocument", StringComparison.OrdinalIgnoreCase));
}
