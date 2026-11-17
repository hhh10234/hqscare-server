using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.InputProducts.DTOs;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.InputProducts.Queries.GetInputProductsPaged;

internal sealed class GetInputProductsPagedQueryHandler(IInputProductQueries queries)
    : IRequestHandler<GetInputProductsPagedQuery, Result<PaginatedList<InputProductDto>>>
{
    public async Task<Result<PaginatedList<InputProductDto>>> Handle(
        GetInputProductsPagedQuery request, CancellationToken cancellationToken)
    {
        var page = await queries.GetPagedListAsync(
            request.PageNumber,
            request.PageSize,
            request.SearchTerm,
            request.Category,
            request.Status,
            cancellationToken);
        return Result.Success(page);
    }
}
