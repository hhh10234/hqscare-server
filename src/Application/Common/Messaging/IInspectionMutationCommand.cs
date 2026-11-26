namespace HQSCare.Application.Common.Messaging;

public interface IInspectionMutationCommand : IContractMutationCommand
{
    Guid DeliveryLotId { get; }
}
