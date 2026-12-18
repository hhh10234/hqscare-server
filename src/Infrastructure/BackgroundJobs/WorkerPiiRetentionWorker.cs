using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HQSCare.Infrastructure.Services;

/// <summary>
/// Background hosted service periodically running <see cref="WorkerPiiRetentionCoordinator"/>.
/// </summary>
internal sealed class WorkerPiiRetentionWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<WorkerPiiRetentionWorker> logger) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);
        while (!stoppingToken.IsCancellationRequested && await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var coordinator = scope.ServiceProvider.GetRequiredService<WorkerPiiRetentionCoordinator>();
                await coordinator.RunPeriodicAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Worker portal PII retention sweep failed.");
            }
        }
    }
}
