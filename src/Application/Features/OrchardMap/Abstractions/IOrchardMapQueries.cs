using HQSCare.Application.Features.OrchardMap.Contracts;
using HQSCare.Application.Features.OrchardMap.Common;

namespace HQSCare.Application.Features.OrchardMap;

public interface IOrchardMapQueries
{
    Task<OrchardMapHeaderResponse?> GetOrchardByOwnerIdAsync(Guid ownerId, CancellationToken ct = default);

    Task<IReadOnlyList<OrchardMapHeaderResponse>> GetOwnedHeadersAsync(
        Guid ownerId, Guid? orchardId, CancellationToken ct = default);

    Task<OrchardMapLayersResponse> GetMapLayersAsync(
        Guid orchardId,
        IReadOnlyCollection<OrchardMapLayer> layers,
        MapBoundingBox? area,
        DateOnly today,
        CancellationToken ct = default);

    Task<MapSearchItemsResponse> SearchAsync(Guid orchardId, OrchardSearchCriteria criteria, CancellationToken ct = default);
}
