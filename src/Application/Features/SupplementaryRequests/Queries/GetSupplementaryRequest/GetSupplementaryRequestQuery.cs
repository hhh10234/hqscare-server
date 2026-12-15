using HQSCare.Domain.Common;
using MediatR;
using HQSCare.Application.Features.SupplementaryRequests.Contracts;

namespace HQSCare.Application.Features.SupplementaryRequests.Queries.GetSupplementaryRequest;

public sealed record GetSupplementaryRequestQuery(Guid Id) : IRequest<Result<SupplementaryRequestDetailResponse>>;
