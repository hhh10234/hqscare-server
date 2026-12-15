using HQSCare.Domain.Common;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InputCoordination.Contracts;

namespace HQSCare.Application.Features.InputCoordination.Commands.PublishInputCampaign;

public sealed record PublishInputCampaignCommand(Guid CampaignId, CampaignVersionInput Body) : ICommand<Result>, IInputCoordinationCommand
{
    Guid? IInputCoordinationCommand.CampaignId => CampaignId;
    Guid? IInputCoordinationCommand.HandoverId => null;
}
