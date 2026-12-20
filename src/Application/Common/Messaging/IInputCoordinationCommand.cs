namespace HQSCare.Application.Common.Messaging;

public interface IInputCoordinationCommand
{
    Guid? CampaignId { get; }
    Guid? HandoverId { get; }
}
