using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.DeliveryLots.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.DeliveryLots.Commands.CancelDeliveryLot;

public sealed record CancelDeliveryLotCommand(Guid DeliveryLotId, byte[] RowVersion, string? Reason)
    : ICommand<Result<DeliveryLotMutationDto>>, IDeliveryLotMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
}
