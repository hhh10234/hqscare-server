using HQSCare.Application.Features.Commitments.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Commitments.Queries.GetCommitmentSummary;

public sealed record GetCommitmentSummaryQuery(Guid ContractId, Guid? ItemId = null) : IRequest<Result<ContractCommitmentSummaryResponse>>;
