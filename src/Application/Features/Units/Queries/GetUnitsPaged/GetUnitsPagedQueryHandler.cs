using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Units.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Units.Queries.GetUnitsPaged;

internal sealed class GetUnitsPagedQueryHandler(IUnitQueries queries)
    : IRequestHandler<GetUnitsPagedQuery, Result<PaginatedList<UnitResponse>>>
{
    public async Task<Result<PaginatedList<UnitResponse>>> Handle(
        GetUnitsPagedQuery request, CancellationToken cancellationToken)
    {
        var page = await queries.GetPagedListAsync(
            request.PageNumber, request.PageSize, request.SearchTerm, request.Status, request.InputProductId, cancellationToken);
        return Result.Success(page);
    }
}
