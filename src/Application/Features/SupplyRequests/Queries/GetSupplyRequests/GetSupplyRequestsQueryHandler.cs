using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.SupplyRequests.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using MediatR;

namespace HQSCare.Application.Features.SupplyRequests.Queries.GetSupplyRequests;

internal sealed class GetSupplyRequestsQueryHandler(ISupplyRequestQueries queries, ICurrentUser currentUser)
    : IRequestHandler<GetSupplyRequestsQuery, Result<PaginatedList<SupplyRequestDetailResponse>>>
{
    public async Task<Result<PaginatedList<SupplyRequestDetailResponse>>> Handle(GetSupplyRequestsQuery request, CancellationToken ct) =>
        Result.Success(await queries.GetPagedAsync(currentUser.Id, currentUser.IsInRole(Roles.CooperativeRepresentative),
            request.Status, request.PageNumber, request.PageSize, ct));
}
