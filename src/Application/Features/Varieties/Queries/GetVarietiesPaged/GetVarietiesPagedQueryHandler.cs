using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Varieties.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.Varieties.Queries.GetVarietiesPaged;

internal sealed class GetVarietiesPagedQueryHandler(IVarietyQueries queries)
    : IRequestHandler<GetVarietiesPagedQuery, Result<PaginatedList<VarietyDto>>>
{
    public async Task<Result<PaginatedList<VarietyDto>>> Handle(
        GetVarietiesPagedQuery request, CancellationToken cancellationToken)
    {
        var page = await queries.GetPagedListAsync(
            request.PageNumber, request.PageSize, request.SearchTerm, request.Status,
            request.FruitTypeId, cancellationToken);
        return Result.Success(page);
    }
}
