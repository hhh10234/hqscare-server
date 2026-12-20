using HQSCare.Domain.Common;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.InputCoordination.Contracts;

namespace HQSCare.Application.Features.InputCoordination.Commands.WithdrawInputDemand;

public sealed record WithdrawInputDemandCommand(Guid CampaignId, Guid Id, WithdrawDemandInput Body) : ICommand<Result>, IInputCoordinationCommand
{
    Guid? IInputCoordinationCommand.CampaignId => CampaignId;
    Guid? IInputCoordinationCommand.HandoverId => null;
}
