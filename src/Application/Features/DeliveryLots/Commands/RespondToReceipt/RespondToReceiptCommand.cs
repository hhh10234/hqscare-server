using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.DeliveryLots.Commands.RespondToReceipt;

// UC-091 Step 5.1: the owner acknowledges ("Acknowledge") or disputes ("Dispute") the weighing of their lot.
public sealed record RespondToReceiptCommand(Guid DeliveryLotId, byte[] RowVersion, string? Action, string? Reason)
    : ICommand<Result<DeliveryLotMutationResponse>>, IDeliveryLotMutationCommand
{
    public const string AcknowledgeAction = "Acknowledge";
    public const string DisputeAction = "Dispute";

    public Guid OutputContractId => Guid.Empty;
}
