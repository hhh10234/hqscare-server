namespace HQSCare.Application.Common.Messaging;

public interface IExistingCommitmentMutationCommand : ICommitmentMutationCommand
{
    Guid CommitmentId { get; }
}
