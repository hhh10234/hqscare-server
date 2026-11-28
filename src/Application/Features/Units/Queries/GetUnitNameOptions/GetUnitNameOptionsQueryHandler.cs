using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Units.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Units.Queries.GetUnitNameOptions;

internal sealed class GetUnitNameOptionsQueryHandler(IUnitQueries queries)
    : IRequestHandler<GetUnitNameOptionsQuery, Result<PaginatedList<UnitNameOptionDto>>>
{
    public async Task<Result<PaginatedList<UnitNameOptionDto>>> Handle(
        GetUnitNameOptionsQuery request, CancellationToken cancellationToken) =>
        Result.Success(await queries.GetNameOptionsAsync(
            request.PageNumber, request.PageSize, request.SearchTerm, request.Status, cancellationToken));
}
