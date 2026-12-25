using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Commitments.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Commitments.Commands.ReconfirmCommitment;

// UC-090: accept the current terms of an item, optionally changing the quantity (AMENDMENT-v0.6 §2).
public sealed record ReconfirmCommitmentCommand(Guid OrchardId, Guid CommitmentId, int? TermsVersion, decimal? Quantity, byte[] RowVersion,
    bool ConfirmAboveExpectedYield = false)
    : ICommand<Result<CommitmentMutationResponse>>, IExistingCommitmentMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
    IReadOnlyList<Guid> ICommitmentMutationCommand.SupplyRequestItemIds => [];
}
