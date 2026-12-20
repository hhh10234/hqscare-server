using HQSCare.Application.Features.Findings.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Findings.Queries.GetFindingById;

public sealed record GetFindingByIdQuery(Guid OrchardId, Guid FindingId) : IRequest<Result<FindingDetailResponse>>;
