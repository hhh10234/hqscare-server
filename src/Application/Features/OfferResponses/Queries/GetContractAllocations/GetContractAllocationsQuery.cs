using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OfferResponses.Queries.GetContractAllocations;

// UC-027: every quota of one contract with the orchard's answer, also for orchards without a commitment.
public sealed record GetContractAllocationsQuery(Guid OutputContractId) : IQuery<Result<IReadOnlyList<ContractAllocationResponse>>>;
