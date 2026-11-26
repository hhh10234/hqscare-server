using HQSCare.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HQSCare.Infrastructure.Storage;

internal sealed class StagedUploadMaintenanceWorker(IServiceScopeFactory scopes, IConfiguration configuration,
    TimeProvider clock, ILogger<StagedUploadMaintenanceWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue<bool>("ContractStorage:MaintenanceEnabled") ||
            AppDomain.CurrentDomain.FriendlyName.Contains("getdocument", StringComparison.OrdinalIgnoreCase) ||
            Environment.GetCommandLineArgs().Any(a => a.Contains("getdocument", StringComparison.OrdinalIgnoreCase))) { return; }
        var seconds = configuration.GetValue<int?>("ContractStorage:MaintenanceIntervalSeconds") ?? 60;
        if (seconds is < 1 or > 3600) { throw new InvalidOperationException("MaintenanceIntervalSeconds must be between 1 and 3600."); }
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopes.CreateScope();
                var result = await scope.ServiceProvider.GetRequiredService<IStagedUploadMaintenance>().RunCycleAsync(stoppingToken);
                if (logger.IsEnabled(LogLevel.Information))
                {
                    logger.LogInformation("Staged upload maintenance completed. Inspected {Inspected}, Recovered {Recovered}, Deleted {Deleted}", result.Inspected, result.Recovered, result.Deleted);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception)
            {
                // Provider messages may include object names or signed request details.
                logger.LogWarning("Staged upload maintenance failed; durable ledger retained for retry.");
            }
            try { await Task.Delay(TimeSpan.FromSeconds(seconds), clock, stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
        }
    }
}
