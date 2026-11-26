using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Commitments.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Commitments.Commands.ReviseCommitment;

public sealed record ReviseCommitmentCommand(Guid OrchardId, Guid CommitmentId, decimal? Quantity, string? Notes,
    string? Reason, byte[] RowVersion) : ICommand<Result<CommitmentMutationDto>>, IExistingCommitmentMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
    IReadOnlyList<Guid> ICommitmentMutationCommand.SupplyRequestItemIds => [];
}
