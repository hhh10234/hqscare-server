using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using HQSCare.Application.Features.DeliveryLots.Contracts;

namespace HQSCare.Application.Features.DeliveryLots.Commands.InspectDeliveryLot;

public sealed record InspectDeliveryLotCommand(Guid DeliveryLotId, byte[] RowVersion, decimal? AcceptedQuantity,
    decimal? RejectedQuantity, string QualityResult, string? Grade, string? RejectionReason)
    : ICommand<Result<InspectedDeliveryLotResponse>>, IInspectionMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
}
