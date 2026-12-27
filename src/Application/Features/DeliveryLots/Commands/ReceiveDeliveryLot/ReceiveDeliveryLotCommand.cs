using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.DeliveryLots.Commands.ReceiveDeliveryLot;

// UC-091 (AMENDMENT-v0.7 §A2): the cooperative records the weighed quantity of a lot awaiting receipt.
public sealed record ReceiveDeliveryLotCommand(Guid DeliveryLotId, byte[] RowVersion, decimal? ReceivedQuantity, string? WeighingNote)
    : ICommand<Result<DeliveryLotMutationResponse>>, IDeliveryLotMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
}
