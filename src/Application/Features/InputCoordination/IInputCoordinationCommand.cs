namespace HQSCare.Application.Features.InputCoordination;

public interface IInputCoordinationCommand
{
    Guid? CampaignId { get; }
    Guid? HandoverId { get; }
}
