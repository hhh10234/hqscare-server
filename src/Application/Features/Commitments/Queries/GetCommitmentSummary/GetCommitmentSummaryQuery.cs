using HQSCare.Application.Features.Commitments.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Commitments.Queries.GetCommitmentSummary;

public sealed record GetCommitmentSummaryQuery(Guid ContractId, Guid? ItemId = null) : IRequest<Result<ContractCommitmentSummaryDto>>;
