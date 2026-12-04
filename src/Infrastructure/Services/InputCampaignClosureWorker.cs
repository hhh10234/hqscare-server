using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.InputCoordination;
using HQSCare.Application.Features.InputCoordination.Commands.CloseExpiredInputCampaign;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HQSCare.Infrastructure.Services;

internal sealed class InputCampaignClosureWorker(IServiceScopeFactory scopeFactory, TimeProvider clock,
    ILogger<InputCampaignClosureWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (AppDomain.CurrentDomain.FriendlyName.Contains("getdocument", StringComparison.OrdinalIgnoreCase) ||
            Environment.GetCommandLineArgs().Any(a => a.Contains("getdocument", StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ExecuteCycleAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Input campaign registration closure cycle failed.");
            }
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(1), clock, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    public async Task ExecuteCycleAsync(CancellationToken ct)
    {
        using var readScope = scopeFactory.CreateScope();
        var ids = await readScope.ServiceProvider.GetRequiredService<IExpiredInputCampaigns>().GetBatchAsync(clock.GetVietnamToday(), ct);
        foreach (var id in ids)
        {
            using var scope = scopeFactory.CreateScope();
            var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new CloseExpiredInputCampaignCommand(id), ct);
            if (result.IsFailure)
            {
                logger.LogWarning("Registration closure failed for campaign {CampaignId} with {ErrorCode}.", id, result.Error.Code);
            }
        }
    }
}
