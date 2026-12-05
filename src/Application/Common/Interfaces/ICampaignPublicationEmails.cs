namespace HQSCare.Application.Common.Interfaces;

public interface ICampaignPublicationEmails
{
    bool TryQueue(Guid campaignId);
}
