using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.FruitTypes.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.FruitTypes.Queries.GetFruitTypeNameOptions;

internal sealed class GetFruitTypeNameOptionsQueryHandler(IFruitTypeQueries queries)
    : IRequestHandler<GetFruitTypeNameOptionsQuery, Result<PaginatedList<FruitTypeNameOptionDto>>>
{
    public async Task<Result<PaginatedList<FruitTypeNameOptionDto>>> Handle(
        GetFruitTypeNameOptionsQuery request, CancellationToken cancellationToken) =>
        Result.Success(await queries.GetNameOptionsAsync(request.PageNumber, request.PageSize,
            request.SearchTerm, request.Status, cancellationToken));
}
