using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Units.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Units.Queries.GetUnitsPaged;

internal sealed class GetUnitsPagedQueryHandler(IUnitQueries queries)
    : IRequestHandler<GetUnitsPagedQuery, Result<PaginatedList<UnitDto>>>
{
    public async Task<Result<PaginatedList<UnitDto>>> Handle(
        GetUnitsPagedQuery request, CancellationToken cancellationToken)
    {
        var page = await queries.GetPagedListAsync(
            request.PageNumber, request.PageSize, request.SearchTerm, request.Status, cancellationToken);
        return Result.Success(page);
    }
}
