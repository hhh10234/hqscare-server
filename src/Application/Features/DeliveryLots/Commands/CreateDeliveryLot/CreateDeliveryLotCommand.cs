using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using HQSCare.Application.Features.DeliveryLots.Contracts;

namespace HQSCare.Application.Features.DeliveryLots.Commands.CreateDeliveryLot;

public sealed record CreateDeliveryLotCommand(Guid OrchardId, string LotCode, Guid SupplyRequestItemId,
    Guid CropSeasonId, Guid ZoneId, Guid? HarvestRecordId, Guid? SupplementaryRequestId, DateOnly? DeliveryDate,
    decimal? DeliveredQuantity, string DeliveryInformation, string? DeliveryTripReference = null, bool ConfirmAboveAllocation = false)
    : ICommand<Result<CreatedDeliveryLotResponse>>, IDeliveryMutationCommand, IPhiSeasonMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
}
