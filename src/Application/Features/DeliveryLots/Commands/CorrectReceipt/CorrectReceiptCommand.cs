using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.DeliveryLots.Commands.CorrectReceipt;

// GBR-136: the cooperative corrects a weighing before inspection; the reason goes to history only.
public sealed record CorrectReceiptCommand(Guid DeliveryLotId, byte[] RowVersion, string? Reason, decimal? ReceivedQuantity, string? WeighingNote)
    : ICommand<Result<DeliveryLotMutationResponse>>, IDeliveryLotMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
}
