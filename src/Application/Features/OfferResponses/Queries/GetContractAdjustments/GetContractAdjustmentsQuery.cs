using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.OfferResponses.Queries.GetContractAdjustments;

// UC-094: commitment adjustment requests of one contract, pending first.
public sealed record GetContractAdjustmentsQuery(Guid OutputContractId) : IQuery<Result<IReadOnlyList<CommitmentAdjustmentResponse>>>;
