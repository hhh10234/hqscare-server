using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.OfferResponses.Queries.GetOrchardAllocations;

// UC-092: allocations of the owner's orchard, optionally only those awaiting an answer.
public sealed record GetOrchardAllocationsQuery(Guid OrchardId, OfferResponseStatus? ResponseStatus)
    : IQuery<Result<IReadOnlyList<OrchardAllocationResponse>>>;
