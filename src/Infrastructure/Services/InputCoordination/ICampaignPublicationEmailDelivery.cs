namespace HQSCare.Infrastructure.Services;

public interface ICampaignPublicationEmailDelivery
{
    Task DeliverAsync(Guid campaignId, CancellationToken ct);
}
