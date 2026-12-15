using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.DeliveryLots.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.DeliveryLots.Commands.UpdateDeliveryLot;

public sealed record UpdateDeliveryLotCommand(Guid DeliveryLotId, byte[] RowVersion, string? Reason, DateOnly? DeliveryDate,
    decimal? DeliveredQuantity, string DeliveryInformation, string? DeliveryTripReference, bool ConfirmAboveAllocation)
    : ICommand<Result<DeliveryLotMutationDto>>, IDeliveryLotSeasonMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
}
