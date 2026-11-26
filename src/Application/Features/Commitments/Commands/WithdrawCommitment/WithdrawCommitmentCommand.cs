using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Commitments.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Commitments.Commands.WithdrawCommitment;

public sealed record WithdrawCommitmentCommand(Guid OrchardId, Guid CommitmentId, string? Reason, byte[] RowVersion)
    : ICommand<Result<CommitmentMutationDto>>, IExistingCommitmentMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
    IReadOnlyList<Guid> ICommitmentMutationCommand.SupplyRequestItemIds => [];
}
