using NetTopologySuite.Geometries;

namespace HQSCare.Application.Features.Orchards.Common;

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
