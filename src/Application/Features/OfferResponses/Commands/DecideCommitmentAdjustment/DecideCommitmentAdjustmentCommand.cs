using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OfferResponses.Commands.DecideCommitmentAdjustment;

// UC-094: the cooperative approves (commitment and allocation drop to the requested quantity) or rejects (note required).
public sealed record DecideCommitmentAdjustmentCommand(Guid AdjustmentId, string? Decision, string? Note, byte[] RowVersion)
    : ICommand<Result<CommitmentAdjustmentResultResponse>>, IOfferMutationCommand
{
    public const string ApproveDecision = "Approve";
    public const string RejectDecision = "Reject";

    public Guid OutputContractId => Guid.Empty;
    public OfferTarget Target => OfferTarget.Adjustment;
    public Guid TargetId => AdjustmentId;
}
