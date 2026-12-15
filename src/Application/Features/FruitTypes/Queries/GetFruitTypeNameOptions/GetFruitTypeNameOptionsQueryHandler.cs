using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.FruitTypes.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.FruitTypes.Queries.GetFruitTypeNameOptions;

internal sealed class GetFruitTypeNameOptionsQueryHandler(IFruitTypeQueries queries)
    : IRequestHandler<GetFruitTypeNameOptionsQuery, Result<PaginatedList<FruitTypeNameOptionResponse>>>
{
    public async Task<Result<PaginatedList<FruitTypeNameOptionResponse>>> Handle(
        GetFruitTypeNameOptionsQuery request, CancellationToken cancellationToken) =>
        Result.Success(await queries.GetNameOptionsAsync(request.PageNumber, request.PageSize,
            request.SearchTerm, request.Status, cancellationToken));
}
