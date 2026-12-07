using System.ComponentModel;
using HQSCare.Application.Features.Orchards.DTOs;

namespace HQSCare.Api.Controllers;

public sealed record CreatePlantingRowRequest(
    string RowName,
    GeoJsonLineStringDto RowLineGeometry);

public sealed record CreatePlantingRowByNameRequest(string RowName, GeoJsonLineStringDto RowLineGeometry);

public sealed record UpdatePlantingRowRequest(
    string RowName,
    GeoJsonLineStringDto RowLineGeometry,
    string RowVersion);

public sealed record AutoGenerateZoneLayoutRequest
{
    public string DirectionMode { get; init; } = string.Empty;
    public int? ReferenceEdgeIndex { get; init; }
    public double? BearingDegrees { get; init; }
    public string RowSizingMode { get; init; } = string.Empty;
    public int? RowCount { get; init; }
    public double? RowSpacingMeters { get; init; }
    public string PositionSizingMode { get; init; } = string.Empty;
    public int? PositionsPerRow { get; init; }
    public double? PlantSpacingMeters { get; init; }

    [DefaultValue(1.5)]
    public double BoundaryMarginMeters { get; init; } = 1.5;

    public string? RowNamePrefix { get; init; }
    public string? ZoneRowVersion { get; init; }

    public AutoGenerateZoneLayoutRequest()
    {
    }

    public AutoGenerateZoneLayoutRequest(
        string directionMode,
        int? referenceEdgeIndex,
        double? bearingDegrees,
        string rowSizingMode,
        int? rowCount,
        double? rowSpacingMeters,
        string positionSizingMode,
        int? positionsPerRow,
        double? plantSpacingMeters,
        double boundaryMarginMeters = 1.5,
        string? rowNamePrefix = null,
        string? zoneRowVersion = null)
    {
        DirectionMode = directionMode;
        ReferenceEdgeIndex = referenceEdgeIndex;
        BearingDegrees = bearingDegrees;
        RowSizingMode = rowSizingMode;
        RowCount = rowCount;
        RowSpacingMeters = rowSpacingMeters;
        PositionSizingMode = positionSizingMode;
        PositionsPerRow = positionsPerRow;
        PlantSpacingMeters = plantSpacingMeters;
        BoundaryMarginMeters = boundaryMarginMeters;
        RowNamePrefix = rowNamePrefix;
        ZoneRowVersion = zoneRowVersion;
    }
}

public sealed record CopyZoneLayoutFromVersionRequest(
    Guid VersionId,
    Guid SourceZoneId,
    bool IncludePositions,
    string ZoneRowVersion);
