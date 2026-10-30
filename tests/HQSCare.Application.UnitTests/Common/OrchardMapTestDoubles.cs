using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.OrchardMap.DTOs;

namespace HQSCare.Application.UnitTests.Common;

public sealed class FakeOrchardMapQueries : IOrchardMapQueries
{
    public Dictionary<Guid, OrchardMapHeaderDto> OrchardsByOwnerId { get; } = [];

    public Task<OrchardMapHeaderDto?> GetOrchardByOwnerIdAsync(Guid ownerId, CancellationToken ct = default)
    {
        return Task.FromResult(OrchardsByOwnerId.GetValueOrDefault(ownerId));
    }
}
