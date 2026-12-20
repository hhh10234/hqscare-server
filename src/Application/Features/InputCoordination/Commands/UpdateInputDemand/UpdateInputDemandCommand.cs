using HQSCare.Domain.Common;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InputCoordination.Contracts;

namespace HQSCare.Application.Features.InputCoordination.Commands.UpdateInputDemand;

public sealed record UpdateInputDemandCommand(Guid CampaignId, Guid Id, UpdateDemandInput Body) : ICommand<Result>, IInputCoordinationCommand
{
    Guid? IInputCoordinationCommand.CampaignId => CampaignId;
    Guid? IInputCoordinationCommand.HandoverId => null;
}
