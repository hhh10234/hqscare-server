using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.MemberOrchards.Queries.GetOwnedOrchards;

internal sealed class GetOwnedOrchardsQueryHandler(IMemberOrchardQueries queries, ICurrentUser currentUser)
    : IRequestHandler<GetOwnedOrchardsQuery, Result<PaginatedList<OwnedOrchardResponse>>>
{
    public async Task<Result<PaginatedList<OwnedOrchardResponse>>> Handle(
        GetOwnedOrchardsQuery request, CancellationToken cancellationToken)
    {
        var page = await queries.GetOwnedPagedAsync(
            currentUser.Id, request.PageNumber, request.PageSize, request.SearchTerm, cancellationToken);
        return Result.Success(page);
    }
}
