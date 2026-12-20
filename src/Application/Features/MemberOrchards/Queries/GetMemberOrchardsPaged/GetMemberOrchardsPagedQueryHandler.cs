using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.MemberOrchards.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.MemberOrchards.Queries.GetMemberOrchardsPaged;

internal sealed class GetMemberOrchardsPagedQueryHandler(IMemberOrchardQueries queries)
    : IRequestHandler<GetMemberOrchardsPagedQuery, Result<PaginatedList<MemberOrchardDetailResponse>>>
{
    public async Task<Result<PaginatedList<MemberOrchardDetailResponse>>> Handle(
        GetMemberOrchardsPagedQuery request, CancellationToken cancellationToken)
    {
        var page = await queries.GetPagedListAsync(
            request.PageNumber, request.PageSize, request.SearchTerm, request.Status, cancellationToken);
        return Result.Success(page);
    }
}
