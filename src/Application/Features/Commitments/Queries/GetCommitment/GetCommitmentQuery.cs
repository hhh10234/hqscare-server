using HQSCare.Application.Features.Commitments.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Commitments.Queries.GetCommitment;

public sealed record GetCommitmentQuery(Guid OrchardId, Guid Id) : IRequest<Result<OutputCommitmentDetailDto>>;
