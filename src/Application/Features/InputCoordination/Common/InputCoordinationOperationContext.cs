namespace HQSCare.Application.Features.InputCoordination.Common;

public sealed class InputCoordinationOperationContext
{
    public Guid? CampaignId { get; private set; }
    public Guid? PublishedCampaignId { get; private set; }
    public void Published(Guid campaignId) => PublishedCampaignId = campaignId;
    public Guid? TakePublication()
    {
        var campaignId = PublishedCampaignId;
        PublishedCampaignId = null;
        return campaignId;
    }
    public void Coordinate(Guid campaignId) => CampaignId = campaignId;
    public bool IsActive { get; private set; }
    public string? Reason { get; private set; }
    public void Begin(string? reason = null)
    {
        IsActive = true;
        Reason = reason;
        PublishedCampaignId = null;
    }
}
