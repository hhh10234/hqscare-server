using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Infrastructure.Security;

internal sealed class SecurityOperationReconciliationWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptions<SecurityOperationOptions> options,
    ILogger<SecurityOperationReconciliationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (AppDomain.CurrentDomain.FriendlyName.Contains("getdocument", StringComparison.OrdinalIgnoreCase)
            || Environment.GetCommandLineArgs().Any(arg => arg.Contains("getdocument", StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        Guid? cursor = null;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // Startup migration precedes the first scan; every page yields even with a persistent Unknown backlog.
                await Task.Delay(TimeSpan.FromSeconds(options.Value.ScanIntervalSeconds), timeProvider, stoppingToken);
                await using var scope = scopeFactory.CreateAsyncScope();
                cursor = await scope.ServiceProvider.GetRequiredService<SecurityOperationReconciler>()
                    .RunPageAsync(cursor, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception)
            {
                logger.LogWarning("Security operation reconciliation scan failed; pending operations are retained");
            }
        }
    }
}
