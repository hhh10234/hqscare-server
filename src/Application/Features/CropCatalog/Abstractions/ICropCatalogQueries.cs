using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CropCatalog.Contracts;

namespace HQSCare.Application.Features.CropCatalog;

public interface ICropCatalogQueries
{
    Task<PaginatedList<CropCatalogFruitTypeResponse>> GetFruitTypesAsync(
        int pageNumber, int pageSize, Guid? fruitTypeId, CropCatalogFilter filter, CancellationToken ct);

    Task<IReadOnlyList<CropCatalogVarietyResponse>> GetVarietiesAsync(
        Guid fruitTypeId, CropCatalogFilter filter, CropCatalogPosition? after, int limit, CancellationToken ct);
}

public sealed record CropCatalogPosition(string Name, Guid Id);
