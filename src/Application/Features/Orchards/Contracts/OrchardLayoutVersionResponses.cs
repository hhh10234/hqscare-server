namespace HQSCare.Application.Features.Orchards.Contracts;

public sealed record OrchardLayoutVersionSummaryResponse(
    Guid Id,
    Guid OrchardId,
    int VersionNumber,
    string VersionName,
    string? Notes,
    string SourceType,
    Guid? CropSeasonId,
    string? CropSeasonName,
    DateTimeOffset CapturedAt,
    int ZoneCount,
    int RowCount,
    int PositionCount,
    int ActivePlantCount);

public sealed record OrchardLayoutVersionDetailResponse(
    Guid Id,
    Guid OrchardId,
    int VersionNumber,
    string VersionName,
    string? Notes,
    string SourceType,
    Guid? CropSeasonId,
    string? CropSeasonName,
    DateTimeOffset CapturedAt,
    int ZoneCount,
    int RowCount,
    int PositionCount,
    int ActivePlantCount,
    GeoJsonPolygon? Boundary,
    double? BoundaryAreaSquareMeters,
    IReadOnlyList<VersionedZoneDetailResponse> Zones);

public sealed record VersionedZoneDetailResponse(
    Guid OriginalZoneId,
    string ZoneName,
    GeoJsonPolygon ZonePolygon,
    double AreaSquareMeters,
    int RowCount,
    int PositionCount,
    int ActivePlantCount,
    IReadOnlyList<VersionedSeasonSummaryResponse> SeasonSummaries,
    IReadOnlyList<VersionedRowDetailResponse> Rows);

public sealed record VersionedSeasonSummaryResponse(
    Guid CropSeasonId,
    string SeasonName,
    Guid VarietyId,
    string VarietyName,
    string Status,
    DateOnly StartDate,
    DateOnly? EndDate,
    int CareTaskCount,
    int FindingCount,
    int InspectionCount,
    int HarvestRecordCount);

public sealed record VersionedRowDetailResponse(
    Guid OriginalRowId,
    string RowName,
    GeoJsonLineString RowLineGeometry,
    double LengthMeters,
    int PositionCount,
    int ActivePlantCount,
    IReadOnlyList<VersionedPositionDetailResponse> Positions);

public sealed record VersionedPositionDetailResponse(
    Guid OriginalPositionId,
    int PositionCode,
    PositionCoordinates Coordinates,
    VersionedPlantSnapshotResponse? PlantAtCapture,
    int HistoricalPlantCount);

public sealed record VersionedPlantSnapshotResponse(
    Guid PlantId,
    Guid VarietyId,
    string VarietyName,
    DateOnly PlantingDate,
    string LifecycleStatus,
    DateOnly StatusEffectiveDate,
    string? StatusReason,
    string? Notes);
