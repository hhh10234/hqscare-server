using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards;

public interface IOrchardQueries
{
    Task<BoundaryDto?> GetBoundaryAsync(Guid orchardId, Guid ownerId, CancellationToken ct = default);

    Task<ZoneDto?> GetZoneByIdAsync(Guid orchardId, Guid zoneId, Guid ownerId, CancellationToken ct = default);

    Task<PaginatedList<ZoneDto>> GetZonesPagedAsync(Guid orchardId, Guid ownerId, int pageNumber, int pageSize, CancellationToken ct = default);

    Task<PaginatedList<ZoneNameOptionDto>> GetZoneNameOptionsAsync(
        Guid orchardId, Guid ownerId, string? searchTerm, int pageNumber, int pageSize, CancellationToken ct = default);

    Task<Result<ZoneMapListDto>> GetAllZonesAsync(Guid orchardId, Guid ownerId, CancellationToken ct = default);

    Task<PlantingRowDto?> GetPlantingRowByIdAsync(Guid orchardId, Guid zoneId, Guid rowId, Guid ownerId, CancellationToken ct = default);

    Task<PaginatedList<PlantingRowDto>> GetPlantingRowsPagedAsync(Guid orchardId, Guid zoneId, Guid ownerId, int pageNumber, int pageSize, CancellationToken ct = default);

    Task<PaginatedList<PlantingRowNameOptionDto>> GetPlantingRowNameOptionsAsync(
        Guid orchardId, Guid zoneId, Guid ownerId, string? searchTerm, int pageNumber, int pageSize, CancellationToken ct = default);

    Task<bool> ZoneBelongsToOrchardAsync(Guid orchardId, Guid zoneId, CancellationToken ct = default);

    Task<bool> OrchardBelongsToOwnerAsync(Guid orchardId, Guid ownerId, CancellationToken ct = default);

    Task<Result<OrchardSpatialSummaryDto>> GetSpatialSummaryAsync(
        Guid orchardId,
        Guid ownerId,
        Guid? zoneId,
        Guid? varietyId,
        string? fruitType,
        bool includeRowBreakdown,
        Guid? fruitTypeId,
        CancellationToken ct = default);
}
