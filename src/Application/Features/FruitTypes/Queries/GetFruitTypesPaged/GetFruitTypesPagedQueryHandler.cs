using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.FruitTypes.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.FruitTypes.Queries.GetFruitTypesPaged;

internal sealed class GetFruitTypesPagedQueryHandler(IFruitTypeQueries queries)
    : IRequestHandler<GetFruitTypesPagedQuery, Result<PaginatedList<FruitTypeResponse>>>
{
    public async Task<Result<PaginatedList<FruitTypeResponse>>> Handle(
        GetFruitTypesPagedQuery request, CancellationToken cancellationToken)
    {
        var page = await queries.GetPagedListAsync(
            request.PageNumber, request.PageSize, request.SearchTerm, request.Status, cancellationToken);
        return Result.Success(page);
    }
}
