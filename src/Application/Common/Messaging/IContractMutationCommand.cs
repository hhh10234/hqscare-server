namespace HQSCare.Application.Common.Messaging;

public interface IContractMutationCommand
{
    Guid OutputContractId { get; }
}
