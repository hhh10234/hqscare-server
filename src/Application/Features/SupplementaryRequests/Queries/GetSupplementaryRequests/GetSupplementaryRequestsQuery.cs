using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Messaging;
using HQSCare.Domain.Common;
using MediatR;
using HQSCare.Application.Features.SupplementaryRequests.Contracts;

namespace HQSCare.Application.Features.SupplementaryRequests.Queries.GetSupplementaryRequests;

public sealed record GetSupplementaryRequestsQuery(int PageNumber = 1, int PageSize = 20)
    : IRequest<Result<PaginatedList<SupplementaryRequestDetailResponse>>>, IPaginatedQuery;
