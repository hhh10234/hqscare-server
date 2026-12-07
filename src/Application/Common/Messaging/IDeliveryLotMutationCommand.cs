namespace HQSCare.Application.Common.Messaging;

// Mutation of an existing delivery lot; the contract lock is resolved from the lot.
public interface IDeliveryLotMutationCommand : IContractMutationCommand
{
    Guid DeliveryLotId { get; }
}
