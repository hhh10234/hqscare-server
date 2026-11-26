namespace HQSCare.Application.Common.Messaging;

public interface ISupplyRequestMutationCommand : IContractMutationCommand
{
    Guid SupplyRequestId { get; }
}
