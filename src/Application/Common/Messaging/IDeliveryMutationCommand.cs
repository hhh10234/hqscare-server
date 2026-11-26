namespace HQSCare.Application.Common.Messaging;

public interface IDeliveryMutationCommand : IContractMutationCommand
{
    Guid OrchardId { get; }
    Guid SupplyRequestItemId { get; }
}
