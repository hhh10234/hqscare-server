namespace HQSCare.Application.Features.InputCoordination;

public sealed class InputCoordinationOperationContext
{
    public Guid? CampaignId { get; private set; }
    public void Coordinate(Guid campaignId) => CampaignId = campaignId;
    public bool IsActive { get; private set; }
    public string? Reason { get; private set; }
    public void Begin(string? reason = null)
    {
        IsActive = true;
        Reason = reason;
    }
}
