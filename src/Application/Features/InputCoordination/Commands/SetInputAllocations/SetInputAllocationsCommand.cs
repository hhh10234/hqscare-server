using HQSCare.Domain.Common;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InputCoordination.Contracts;

namespace HQSCare.Application.Features.InputCoordination.Commands.SetInputAllocations;

public sealed record SetInputAllocationsCommand(Guid CampaignId, SetAllocationsInput Body) : ICommand<Result>, IInputCoordinationCommand
{
    Guid? IInputCoordinationCommand.CampaignId => CampaignId;
    Guid? IInputCoordinationCommand.HandoverId => null;
}
