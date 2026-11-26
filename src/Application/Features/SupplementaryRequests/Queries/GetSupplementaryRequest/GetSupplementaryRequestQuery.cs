using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.SupplementaryRequests.Queries.GetSupplementaryRequest;

public sealed record GetSupplementaryRequestQuery(Guid Id) : IRequest<Result<SupplementaryRequestDetailDto>>;
