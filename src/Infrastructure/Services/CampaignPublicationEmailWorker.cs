using System.Threading.Channels;
using HQSCare.Application.Common.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HQSCare.Infrastructure.Services;

internal sealed class CampaignPublicationEmailWorker(
    IServiceScopeFactory scopeFactory, ILogger<CampaignPublicationEmailWorker> logger)
    : BackgroundService, ICampaignPublicationEmails
{
    private readonly Channel<Guid> _campaigns = Channel.CreateBounded<Guid>(new BoundedChannelOptions(100)
    {
        SingleReader = true,
        FullMode = BoundedChannelFullMode.Wait
    });

    public bool TryQueue(Guid campaignId)
    {
        if (_campaigns.Writer.TryWrite(campaignId))
        {
            return true;
        }

        logger.LogWarning("Campaign email queue is full. Email skipped for campaign {CampaignId}.", campaignId);
        return false;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var campaignId in _campaigns.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                await DeliverAsync(campaignId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // SMTP exceptions may contain recipient addresses; log the type and campaign only.
                logger.LogWarning("Campaign email batch failed for {CampaignId}. Failure type {FailureType}.", campaignId, ex.GetType().Name);
            }
        }
    }

    public async Task DeliverAsync(Guid campaignId, CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ICampaignPublicationEmailDelivery>().DeliverAsync(campaignId, ct);
    }
}
