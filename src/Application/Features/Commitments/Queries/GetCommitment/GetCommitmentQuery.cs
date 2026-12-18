using HQSCare.Application.Features.Commitments.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Commitments.Queries.GetCommitment;

public sealed record GetCommitmentQuery(Guid OrchardId, Guid Id) : IRequest<Result<OutputCommitmentDetailResponse>>;
