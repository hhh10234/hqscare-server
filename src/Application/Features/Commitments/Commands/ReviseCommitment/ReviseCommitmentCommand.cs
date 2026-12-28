using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Commitments.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Commitments.Commands.ReviseCommitment;

// TermsVersion: the item version the owner reviewed; omitted means the current one (AMENDMENT-v0.6 §2).
public sealed record ReviseCommitmentCommand(Guid OrchardId, Guid CommitmentId, decimal? Quantity, string? Notes,
    string? Reason, byte[] RowVersion, int? TermsVersion = null, bool ConfirmAboveExpectedYield = false) : ICommand<Result<CommitmentMutationResponse>>, IExistingCommitmentMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
    IReadOnlyList<Guid> ICommitmentMutationCommand.SupplyRequestItemIds => [];
}
