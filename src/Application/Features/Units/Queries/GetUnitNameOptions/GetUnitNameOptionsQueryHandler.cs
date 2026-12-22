using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Units.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Units.Queries.GetUnitNameOptions;

internal sealed class GetUnitNameOptionsQueryHandler(IUnitQueries queries)
    : IRequestHandler<GetUnitNameOptionsQuery, Result<PaginatedList<UnitNameOptionResponse>>>
{
    public async Task<Result<PaginatedList<UnitNameOptionResponse>>> Handle(
        GetUnitNameOptionsQuery request, CancellationToken cancellationToken) =>
        Result.Success(await queries.GetNameOptionsAsync(
            request.PageNumber, request.PageSize, request.SearchTerm, request.Status, request.InputProductId, cancellationToken));
}
