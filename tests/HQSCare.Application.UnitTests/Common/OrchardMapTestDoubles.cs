using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.OrchardMap.Contracts;
using HQSCare.Application.Features.OrchardMap.Common;

namespace HQSCare.Application.UnitTests.Common;

public sealed class FakeOrchardMapQueries : IOrchardMapQueries
{
    public Dictionary<Guid, OrchardMapHeaderResponse> OrchardsByOwnerId { get; } = [];
    public List<(Guid OwnerId, OrchardMapHeaderResponse Header)> AdditionalOrchards { get; } = [];
    public OrchardMapLayersResponse LayersResult { get; set; } = new([], [], [], []);
    public int GetMapLayersCallCount { get; private set; }
    public Guid? LastOrchardId { get; private set; }
    public IReadOnlyCollection<OrchardMapLayer>? LastLayers { get; private set; }
    public MapBoundingBox? LastArea { get; private set; }
    public DateOnly? LastToday { get; private set; }
    public MapSearchItemsResponse SearchResult { get; set; } = new([], [], [], [], []);
    public int SearchCallCount { get; private set; }
    public Guid? LastSearchOrchardId { get; private set; }
    public OrchardSearchCriteria? LastSearchCriteria { get; private set; }

    public Task<OrchardMapHeaderResponse?> GetOrchardByOwnerIdAsync(Guid ownerId, CancellationToken ct = default)
    {
        return Task.FromResult(OrchardsByOwnerId.GetValueOrDefault(ownerId));
    }

    public Task<IReadOnlyList<OrchardMapHeaderResponse>> GetOwnedHeadersAsync(
        Guid ownerId, Guid? orchardId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var owned = AdditionalOrchards.Where(o => o.OwnerId == ownerId).Select(o => o.Header).ToList();
        if (OrchardsByOwnerId.TryGetValue(ownerId, out var first))
        {
            owned.Add(first);
        }

        IReadOnlyList<OrchardMapHeaderResponse> result = owned
            .Where(o => !orchardId.HasValue || o.OrchardId == orchardId.Value)
            .OrderBy(o => o.OrchardId).Take(2).ToArray();
        return Task.FromResult(result);
    }

    public Task<OrchardMapLayersResponse> GetMapLayersAsync(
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

    public Task<MapSearchItemsResponse> SearchAsync(Guid orchardId, OrchardSearchCriteria criteria, CancellationToken ct = default)
    {
        SearchCallCount++;
        LastSearchOrchardId = orchardId;
        LastSearchCriteria = criteria;
        return Task.FromResult(SearchResult);
    }
}
