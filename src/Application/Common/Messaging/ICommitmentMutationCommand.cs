namespace HQSCare.Application.Common.Messaging;

public interface ICommitmentMutationCommand : IContractMutationCommand
{
    Guid OrchardId { get; }
    IReadOnlyList<Guid> SupplyRequestItemIds { get; }
}
