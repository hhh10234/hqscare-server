using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OfferResponses.Commands.RequestCommitmentAdjustment;

// UC-094 (F6): once its allocation is accepted the owner asks to lower the commitment; one pending request per commitment.
public sealed record RequestCommitmentAdjustmentCommand(Guid OrchardId, Guid CommitmentId, decimal? RequestedQuantity, string? Reason,
    byte[] RowVersion) : ICommand<Result<CommitmentAdjustmentResultResponse>>, IExistingCommitmentMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
    IReadOnlyList<Guid> ICommitmentMutationCommand.SupplyRequestItemIds => [];
}
