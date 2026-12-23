using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OfferResponses.Commands.RespondToSupplementary;

// UC-093: the owner accepts or declines a supplementary request within its response deadline.
public sealed record RespondToSupplementaryCommand(Guid OrchardId, Guid SupplementaryRequestId, string? Action, string? Reason, byte[] RowVersion)
    : ICommand<Result<OfferResultResponse>>, IOfferMutationCommand
{
    public Guid OutputContractId => Guid.Empty;
    public OfferTarget Target => OfferTarget.Supplementary;
    public Guid TargetId => SupplementaryRequestId;
}
