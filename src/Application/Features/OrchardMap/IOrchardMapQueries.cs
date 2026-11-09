using HQSCare.Application.Features.OrchardMap.DTOs;

namespace HQSCare.Application.Features.OrchardMap;

public interface IOrchardMapQueries
{
    Task<OrchardMapHeaderDto?> GetOrchardByOwnerIdAsync(Guid ownerId, CancellationToken ct = default);

    Task<OrchardMapLayersDto> GetMapLayersAsync(
        Guid orchardId,
        IReadOnlyCollection<OrchardMapLayer> layers,
        MapBoundingBox? area,
        DateOnly today,
        CancellationToken ct = default);

    Task<MapSearchItemsDto> SearchAsync(Guid orchardId, OrchardSearchCriteria criteria, CancellationToken ct = default);
}
