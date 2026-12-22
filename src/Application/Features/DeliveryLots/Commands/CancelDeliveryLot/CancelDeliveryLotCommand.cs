using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.DeliveryLots.Commands.CancelDeliveryLot;

public sealed record CancelDeliveryLotCommand(Guid DeliveryLotId, byte[] RowVersion, string? Reason)
    : ICommand<Result<DeliveryLotMutationResponse>>, IDeliveryLotMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
}
