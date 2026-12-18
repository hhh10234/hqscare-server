using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Features.Commitments.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Commitments.Commands.SubmitCommitments;

public sealed record SubmitCommitmentsCommand(Guid OrchardId, IReadOnlyList<SubmitCommitmentItem> Items)
    : ICommand<Result<CommitmentBatchResultResponse>>, ICommitmentMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
    IReadOnlyList<Guid> ICommitmentMutationCommand.SupplyRequestItemIds => Items.Select(i => i.SupplyRequestItemId).ToArray();
}

public sealed record SubmitCommitmentItem(Guid SupplyRequestItemId, decimal? Quantity, string? Notes);
