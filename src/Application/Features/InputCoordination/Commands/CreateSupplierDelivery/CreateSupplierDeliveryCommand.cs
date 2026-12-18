using HQSCare.Application.Features.InputCoordination.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.InputCoordination.Commands.CreateSupplierDelivery;

public sealed record CreateSupplierDeliveryCommand(Guid CampaignId, CreateSupplierDeliveryInput Body) : ICommand<Result<CoordinationResourceResponse>>, IInputCoordinationCommand
{
    Guid? IInputCoordinationCommand.CampaignId => CampaignId;
    Guid? IInputCoordinationCommand.HandoverId => null;
}
