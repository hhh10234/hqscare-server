using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.OrchardMap.DTOs;

namespace HQSCare.Application.UnitTests.Common;

public sealed class FakeOrchardMapQueries : IOrchardMapQueries
{
    public Dictionary<Guid, OrchardMapHeaderDto> OrchardsByOwnerId { get; } = [];
    public OrchardMapLayersDto LayersResult { get; set; } = new([], [], [], []);
    public int GetMapLayersCallCount { get; private set; }
    public Guid? LastOrchardId { get; private set; }
    public IReadOnlyCollection<OrchardMapLayer>? LastLayers { get; private set; }
    public MapBoundingBox? LastArea { get; private set; }
    public DateOnly? LastToday { get; private set; }
    public MapSearchItemsDto SearchResult { get; set; } = new([], [], [], [], []);
    public int SearchCallCount { get; private set; }
    public Guid? LastSearchOrchardId { get; private set; }
    public OrchardSearchCriteria? LastSearchCriteria { get; private set; }

    public Task<OrchardMapHeaderDto?> GetOrchardByOwnerIdAsync(Guid ownerId, CancellationToken ct = default)
    {
        return Task.FromResult(OrchardsByOwnerId.GetValueOrDefault(ownerId));
    }

    public Task<OrchardMapLayersDto> GetMapLayersAsync(
        Guid orchardId,
        IReadOnlyCollection<OrchardMapLayer> layers,
        MapBoundingBox? area,
        DateOnly today,
        CancellationToken ct = default)
    {
        GetMapLayersCallCount++;
        LastOrchardId = orchardId;
        LastLayers = layers;
        LastArea = area;
        LastToday = today;
        return Task.FromResult(LayersResult);
    }

    public Task<MapSearchItemsDto> SearchAsync(Guid orchardId, OrchardSearchCriteria criteria, CancellationToken ct = default)
    {
        SearchCallCount++;
        LastSearchOrchardId = orchardId;
        LastSearchCriteria = criteria;
        return Task.FromResult(SearchResult);
    }
}
