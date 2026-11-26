using HQSCare.Application.Common.Models;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.SupplementaryRequests.Queries.GetSupplementaryRequests;

public sealed record GetSupplementaryRequestsQuery(int PageNumber = 1, int PageSize = 20)
    : IRequest<Result<PaginatedList<SupplementaryRequestDetailDto>>>;
