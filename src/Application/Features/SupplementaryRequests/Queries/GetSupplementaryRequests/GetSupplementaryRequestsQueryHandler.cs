using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using MediatR;

namespace HQSCare.Application.Features.SupplementaryRequests.Queries.GetSupplementaryRequests;

internal sealed class GetSupplementaryRequestsQueryHandler(ISupplementaryRequestQueries queries, ICurrentUser actor)
    : IRequestHandler<GetSupplementaryRequestsQuery, Result<PaginatedList<SupplementaryRequestDetailDto>>>
{
    public async Task<Result<PaginatedList<SupplementaryRequestDetailDto>>> Handle(GetSupplementaryRequestsQuery request, CancellationToken ct) =>
        Result.Success(await queries.GetPagedAsync(actor.Id, actor.IsInRole(Roles.CooperativeRepresentative), request.PageNumber, request.PageSize, ct));
}
