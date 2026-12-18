using HQSCare.Domain.Common;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InputCoordination.Contracts;

namespace HQSCare.Application.Features.InputCoordination.Commands.ConfirmInputHandover;

public sealed record ConfirmInputHandoverCommand(Guid Id, ConfirmHandoverInput Body) : ICommand<Result>, IInputCoordinationCommand
{
    Guid? IInputCoordinationCommand.CampaignId => null;
    Guid? IInputCoordinationCommand.HandoverId => Id;
}
