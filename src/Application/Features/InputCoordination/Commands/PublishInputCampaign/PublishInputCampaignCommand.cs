using HQSCare.Domain.Common;
using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.InputCoordination.Commands.PublishInputCampaign;

public sealed record PublishInputCampaignCommand(Guid CampaignId, CampaignVersionInput Body) : ICommand<Result>, IInputCoordinationCommand
{
    Guid? IInputCoordinationCommand.CampaignId => CampaignId;
    Guid? IInputCoordinationCommand.HandoverId => null;
}
