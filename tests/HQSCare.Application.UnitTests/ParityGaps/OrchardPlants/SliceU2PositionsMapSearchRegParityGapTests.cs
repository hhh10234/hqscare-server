using HQSCare.Application.Features.Plants.Validation;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using NetTopologySuite.Geometries;
using NUnit.Framework;
using MapGeoJsonPolygonDto = HQSCare.Application.Features.OrchardMap.Contracts.GeoJsonPolygon;
using HQSCare.Application.Features.OrchardMap.Common;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.UnitTests.ParityGaps;

[TestFixture]
public sealed partial class SliceU2PositionsMapSearchRegParityGapTests
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly byte[] _rowVersionA = [1, 2, 3, 4, 5, 6, 7, 8];
    private static readonly byte[] _rowVersionB = [8, 7, 6, 5, 4, 3, 2, 1];
    private static readonly DateTimeOffset _fixedUtcNow = new(2026, 11, 6, 3, 0, 0, TimeSpan.Zero); // 10:00 UTC+7
    private static readonly DateOnly _fixedVnToday = new(2026, 11, 6);
    private static readonly DateOnly _defaultPlantingDate = new(2026, 11, 1);

    private static readonly MapGeoJsonPolygonDto _mapBoundaryDto = new(
        "Polygon",
        [[[106.0, 10.0], [106.5, 10.0], [106.5, 10.5], [106.0, 10.5], [106.0, 10.0]]]);

    private static readonly OrchardObjectType[] _searchAllTypes =
        [OrchardObjectType.Zone, OrchardObjectType.Row, OrchardObjectType.Position, OrchardObjectType.Plant];

    private static readonly int[] _nonPositiveCounts = [0, -1];
    private static readonly double[] _outOfRangeLatitudes = [-91.0, 91.0];
    private static readonly double[] _nonFiniteDoubles = [double.NaN, double.PositiveInfinity, double.NegativeInfinity];
    private static readonly string?[] _blankNullableStrings = [null, string.Empty, "   "];
    private static readonly string[] _blankNonNullStrings = [string.Empty, "   "];
    private static readonly PlantLifecycleStatus[] _nonActiveStatuses =
        [PlantLifecycleStatus.Dead, PlantLifecycleStatus.Removed, PlantLifecycleStatus.Ended];

    private static readonly string[] _generateModeDuplicateErrorCodes =
        [PlantPositionValidationCodes.ModeInvalid, PlantPositionValidationCodes.ModeInvalid];

    private static readonly string[] _snapshotTokenMissingErrorCodes =
        [PlantPositionValidationCodes.LayoutSnapshotTokenRequired, PlantPositionValidationCodes.LayoutSnapshotTokenInvalidFormat];

    private static readonly string[] _rowVersionMissingErrorCodes =
        [PlantPositionValidationCodes.RowVersionRequired, PlantPositionValidationCodes.RowVersionInvalidFormat];

    private static readonly string[] _longitudeDualErrorCodes =
        [PlantPositionValidationCodes.CoordinatesInvalidFormat, PlantPositionValidationCodes.CoordinatesLongitudeOutOfRange];

    private static readonly string[] _latitudeDualErrorCodes =
        [PlantPositionValidationCodes.CoordinatesInvalidFormat, PlantPositionValidationCodes.CoordinatesLatitudeOutOfRange];

    private static readonly string[] _positionIdsNullErrorCodes =
        [RegisterPlantsValidationCodes.PositionIdsRequired, RegisterPlantsValidationCodes.PositionIdsEmpty];

    private static readonly string[] _confirmationTokenBlankErrorCodes =
        [RegisterPlantsValidationCodes.ConfirmationSnapshotTokenRequired, RegisterPlantsValidationCodes.ConfirmationSnapshotTokenInvalid];

    private static Polygon CreateZonePolygon(double minX = 105.0, double minY = 10.0, double maxX = 106.0, double maxY = 11.0) =>
        _geometryFactory.CreatePolygon(
        [
            new Coordinate(minX, minY),
            new Coordinate(maxX, minY),
            new Coordinate(maxX, maxY),
            new Coordinate(minX, maxY),
            new Coordinate(minX, minY)
        ]);

    private static LineString CreateRowLine(double x1 = 105.2, double y1 = 10.2, double x2 = 105.8, double y2 = 10.8) =>
        _geometryFactory.CreateLineString([new Coordinate(x1, y1), new Coordinate(x2, y2)]);

    private static Polygon CreateZoneWithHolePolygon()
    {
        var outerShell = _geometryFactory.CreateLinearRing(
        [
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        ]);

        var interiorHole = _geometryFactory.CreateLinearRing(
        [
            new Coordinate(105.72, 10.02),
            new Coordinate(105.72, 10.04),
            new Coordinate(105.74, 10.04),
            new Coordinate(105.74, 10.02),
            new Coordinate(105.72, 10.02)
        ]);

        return _geometryFactory.CreatePolygon(outerShell, [interiorHole]);
    }

    private static void SetId(BaseEntity entity, Guid id) =>
        typeof(BaseEntity).GetProperty(nameof(BaseEntity.Id))!.SetValue(entity, id);

    private static void SetZoneRowVersion(Zone zone, byte[] rv) =>
        typeof(Zone).GetProperty(nameof(Zone.RowVersion))!.SetValue(zone, rv);

    private static void SetRowRowVersion(PlantingRow row, byte[] rv) =>
        typeof(PlantingRow).GetProperty(nameof(PlantingRow.RowVersion))!.SetValue(row, rv);

    private static void SetPositionRowVersion(PlantPosition pos, byte[] rv) =>
        typeof(PlantPosition).GetProperty(nameof(PlantPosition.RowVersion))!.SetValue(pos, rv);
}
