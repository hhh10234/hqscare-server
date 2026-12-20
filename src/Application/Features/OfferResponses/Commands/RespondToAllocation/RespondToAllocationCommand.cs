using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OfferResponses.Commands.RespondToAllocation;

// UC-092: the owner accepts ("Accept") or declines ("Decline", reason required) an allocation within its response deadline.
public sealed record RespondToAllocationCommand(Guid OrchardId, Guid AllocationId, string? Action, string? Reason, byte[] RowVersion)
    : ICommand<Result<OfferResponseResultDto>>, IOfferMutationCommand
{
    public const string AcceptAction = "Accept";
    public const string DeclineAction = "Decline";

    public Guid OutputContractId => Guid.Empty;
    public OfferTarget Target => OfferTarget.Allocation;
    public Guid TargetId => AllocationId;
}
