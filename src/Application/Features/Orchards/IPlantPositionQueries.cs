using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;
using NetTopologySuite.Geometries;

namespace HQSCare.Application.Features.Orchards;

public sealed record RowPreviewSnapshot(
    Guid OrchardId,
    bool IsOrchardActive,
    Guid ZoneId,
    Polygon ZonePolygon,
    byte[] ZoneRowVersion,
    Guid RowId,
    LineString RowLineGeometry,
    byte[] RowRowVersion,
    IReadOnlyList<DetachedPlantPosition> ExistingPositions,
    bool HasPlants,
    bool AnyHistoryOnExistingPositions);

public interface IPlantPositionQueries
{
    Task<Result<RowPreviewSnapshot>> GetRowPreviewSnapshotAsync(
        Guid orchardId,
        Guid zoneId,
        Guid rowId,
        Guid ownerId,
        CancellationToken ct = default);

    Task<Result<PlantPositionListResponse>> GetPositionsListAsync(
        Guid orchardId,
        Guid zoneId,
        Guid rowId,
        Guid ownerId,
        CancellationToken ct = default);
}
