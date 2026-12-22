using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using MediatR;
using HQSCare.Application.Features.SupplementaryRequests.Contracts;

namespace HQSCare.Application.Features.SupplementaryRequests.Queries.GetSupplementaryRequests;

internal sealed class GetSupplementaryRequestsQueryHandler(ISupplementaryRequestQueries queries, ICurrentUser actor)
    : IRequestHandler<GetSupplementaryRequestsQuery, Result<PaginatedList<SupplementaryRequestDetailResponse>>>
{
    public async Task<Result<PaginatedList<SupplementaryRequestDetailResponse>>> Handle(GetSupplementaryRequestsQuery request, CancellationToken ct) =>
        Result.Success(await queries.GetPagedAsync(actor.Id, actor.IsInRole(Roles.CooperativeRepresentative), request.PageNumber, request.PageSize, ct));
}
