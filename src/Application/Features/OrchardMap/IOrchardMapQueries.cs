using HQSCare.Application.Features.OrchardMap.DTOs;

namespace HQSCare.Application.Features.OrchardMap;

public interface IOrchardMapQueries
{
    Task<OrchardMapHeaderDto?> GetOrchardByOwnerIdAsync(Guid ownerId, CancellationToken ct = default);
}
