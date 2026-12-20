using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.DeliveryLots.Commands.InspectDeliveryLot;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.DeliveryLots.Commands.CorrectInspection;

public sealed record CorrectInspectionCommand(Guid DeliveryLotId, byte[] RowVersion, string? Reason, decimal? AcceptedQuantity,
    decimal? RejectedQuantity, string QualityResult, string? Grade, string? RejectionReason,
    decimal? DowngradedQuantity = null, decimal? ReturnedQuantity = null, decimal? DestroyedQuantity = null, string? DestructionReason = null)
    : ICommand<Result<InspectedDeliveryLotDto>>, IInspectionMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
}
