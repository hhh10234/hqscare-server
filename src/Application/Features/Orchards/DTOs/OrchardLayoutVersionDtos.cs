namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record OrchardLayoutVersionSummaryDto(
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

public sealed record OrchardLayoutVersionDetailDto(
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
    GeoJsonPolygonDto? Boundary,
    double? BoundaryAreaSquareMeters,
    IReadOnlyList<VersionedZoneDetailDto> Zones);

public sealed record VersionedZoneDetailDto(
    Guid OriginalZoneId,
    string ZoneName,
    GeoJsonPolygonDto ZonePolygon,
    double AreaSquareMeters,
    int RowCount,
    int PositionCount,
    int ActivePlantCount,
    IReadOnlyList<VersionedSeasonSummaryDto> SeasonSummaries,
    IReadOnlyList<VersionedRowDetailDto> Rows);

public sealed record VersionedSeasonSummaryDto(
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

public sealed record VersionedRowDetailDto(
    Guid OriginalRowId,
    string RowName,
    GeoJsonLineStringDto RowLineGeometry,
    double LengthMeters,
    int PositionCount,
    int ActivePlantCount,
    IReadOnlyList<VersionedPositionDetailDto> Positions);

public sealed record VersionedPositionDetailDto(
    Guid OriginalPositionId,
    int PositionCode,
    PositionCoordinatesDto Coordinates,
    VersionedPlantSnapshotDto? PlantAtCapture,
    int HistoricalPlantCount);

public sealed record VersionedPlantSnapshotDto(
    Guid PlantId,
    Guid VarietyId,
    string VarietyName,
    DateOnly PlantingDate,
    string LifecycleStatus,
    DateOnly StatusEffectiveDate,
    string? StatusReason,
    string? Notes);
