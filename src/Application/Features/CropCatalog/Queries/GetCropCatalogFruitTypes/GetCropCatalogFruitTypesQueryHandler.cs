using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropCatalog.Contracts;
using HQSCare.Domain.Common;
using MediatR;

namespace HQSCare.Application.Features.CropCatalog.Queries.GetCropCatalogFruitTypes;

internal sealed class GetCropCatalogFruitTypesQueryHandler(ICropCatalogQueries queries)
    : IRequestHandler<GetCropCatalogFruitTypesQuery, Result<PaginatedList<CropCatalogFruitTypeResponse>>>
{
    public async Task<Result<PaginatedList<CropCatalogFruitTypeResponse>>> Handle(
        GetCropCatalogFruitTypesQuery request, CancellationToken cancellationToken)
    {
        var filter = CropCatalogFilter.Create(request.SearchTerm, request.Status, request.FilterScope);
        return Result.Success(await queries.GetFruitTypesAsync(
            request.PageNumber, request.PageSize, request.FruitTypeId, filter, cancellationToken));
    }
}
