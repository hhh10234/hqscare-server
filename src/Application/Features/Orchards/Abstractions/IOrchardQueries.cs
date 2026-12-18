using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.Orchards;

public interface IOrchardQueries
{
    Task<BoundaryResponse?> GetBoundaryAsync(Guid orchardId, Guid ownerId, CancellationToken ct = default);

    Task<ZoneResponse?> GetZoneByIdAsync(Guid orchardId, Guid zoneId, Guid ownerId, CancellationToken ct = default);

    Task<PaginatedList<ZoneResponse>> GetZonesPagedAsync(Guid orchardId, Guid ownerId, int pageNumber, int pageSize, CancellationToken ct = default);

    Task<PaginatedList<ZoneNameOptionResponse>> GetZoneNameOptionsAsync(
        Guid orchardId, Guid ownerId, string? searchTerm, int pageNumber, int pageSize, CancellationToken ct = default);

    Task<Result<ZoneMapListResponse>> GetAllZonesAsync(Guid orchardId, Guid ownerId, CancellationToken ct = default);

    Task<PlantingRowResponse?> GetPlantingRowByIdAsync(Guid orchardId, Guid zoneId, Guid rowId, Guid ownerId, CancellationToken ct = default);

    Task<PaginatedList<PlantingRowResponse>> GetPlantingRowsPagedAsync(Guid orchardId, Guid zoneId, Guid ownerId, int pageNumber, int pageSize, CancellationToken ct = default);

    Task<PaginatedList<PlantingRowNameOptionResponse>> GetPlantingRowNameOptionsAsync(
        Guid orchardId, Guid zoneId, Guid ownerId, string? searchTerm, int pageNumber, int pageSize, CancellationToken ct = default);

    Task<bool> ZoneBelongsToOrchardAsync(Guid orchardId, Guid zoneId, CancellationToken ct = default);

    Task<bool> OrchardBelongsToOwnerAsync(Guid orchardId, Guid ownerId, CancellationToken ct = default);

    Task<Result<OrchardSpatialSummaryResponse>> GetSpatialSummaryAsync(
        Guid orchardId,
        Guid ownerId,
        Guid? zoneId,
        Guid? varietyId,
        bool includeRowBreakdown,
        Guid? fruitTypeId,
        CancellationToken ct = default);

    Task<PaginatedList<OrchardLayoutVersionSummaryResponse>> GetLayoutVersionsPagedAsync(
        Guid orchardId,
        int pageNumber,
        int pageSize,
        Guid? cropSeasonId,
        string? sourceType,
        CancellationToken ct = default);

    Task<Result<OrchardLayoutVersionDetailResponse>> GetLayoutVersionDetailByIdAsync(
        Guid orchardId,
        Guid versionId,
        CancellationToken ct = default);
}
