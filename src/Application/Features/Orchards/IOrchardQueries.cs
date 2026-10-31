using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.DTOs;

namespace HQSCare.Application.Features.Orchards;

public interface IOrchardQueries
{
    Task<BoundaryDto?> GetBoundaryAsync(Guid orchardId, Guid ownerId, CancellationToken ct = default);

    Task<ZoneDto?> GetZoneByIdAsync(Guid orchardId, Guid zoneId, Guid ownerId, CancellationToken ct = default);

    Task<PaginatedList<ZoneDto>> GetZonesPagedAsync(Guid orchardId, Guid ownerId, int pageNumber, int pageSize, CancellationToken ct = default);

    Task<bool> OrchardBelongsToOwnerAsync(Guid orchardId, Guid ownerId, CancellationToken ct = default);
}
