namespace HQSCare.Application.Common.Interfaces;

public interface ICampaignPublicationEmailDelivery
{
    Task DeliverAsync(Guid campaignId, CancellationToken ct);
}
