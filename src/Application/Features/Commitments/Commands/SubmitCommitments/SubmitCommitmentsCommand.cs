using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Commitments.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Commitments.Commands.SubmitCommitments;

public sealed record SubmitCommitmentsCommand(Guid OrchardId, IReadOnlyList<SubmitCommitmentItem> Items, bool ConfirmAboveExpectedYield = false)
    : ICommand<Result<CommitmentBatchResultResponse>>, ICommitmentMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
    IReadOnlyList<Guid> ICommitmentMutationCommand.SupplyRequestItemIds => Items.Select(i => i.SupplyRequestItemId).ToArray();
}

// TermsVersion: the item version the owner reviewed; omitted means the current one (AMENDMENT-v0.6 §2).
public sealed record SubmitCommitmentItem(Guid SupplyRequestItemId, decimal? Quantity, string? Notes, int? TermsVersion = null);
