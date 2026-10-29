using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class SpatialHierarchyEntityTests
{
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly GeometryFactory _srid3857Factory = new(new PrecisionModel(), 3857);

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2, GeometryFactory? factory = null)
    {
        var f = factory ?? _geometryFactory;
        return f.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);
    }

    private static LineString CreateLineString(double x1, double y1, double x2, double y2, GeometryFactory? factory = null)
    {
        var f = factory ?? _geometryFactory;
        return f.CreateLineString([
            new Coordinate(x1, y1),
            new Coordinate(x2, y2)
        ]);
    }

    private static Point CreatePoint(double x, double y, GeometryFactory? factory = null)
    {
        var f = factory ?? _geometryFactory;
        return f.CreatePoint(new Coordinate(x, y));
    }

    [Test]
    public void Zone_Create_WithValidParameters_ShouldInitializeCorrectly()
    {
        var orchardId = Guid.NewGuid();
        var poly = CreatePolygon(106.0, 10.0, 106.1, 10.1);

        var zone = Zone.Create(orchardId, "  zn-01  ", "  Khu Vực 1  ", poly);

        Assert.Multiple(() =>
        {
            Assert.That(zone.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(zone.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(zone.ZoneCode, Is.EqualTo("ZN-01"));
            Assert.That(zone.ZoneName, Is.EqualTo("Khu Vực 1"));
            Assert.That(zone.ZonePolygon, Is.EqualTo(poly));
            Assert.That(zone.PlantingRows, Is.Empty);
        });
    }

    [Test]
    public void Zone_Create_WithInvalidParameters_ShouldThrowArgumentException()
    {
        var poly = CreatePolygon(106.0, 10.0, 106.1, 10.1);
        var invalidSridPoly = CreatePolygon(106.0, 10.0, 106.1, 10.1, _srid3857Factory);

        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentException>(() => Zone.Create(Guid.Empty, "Z01", "Zone 1", poly));
            Assert.Throws<ArgumentException>(() => Zone.Create(Guid.NewGuid(), "", "Zone 1", poly));
            Assert.Throws<ArgumentException>(() => Zone.Create(Guid.NewGuid(), "Z01", "", poly));
            Assert.Throws<ArgumentException>(() => Zone.Create(Guid.NewGuid(), "Z01", "Zone 1", invalidSridPoly));
        });
    }

    [Test]
    public void Zone_ValidateWithinOrchard_ShouldPassWhenCoveredAndFailWhenOutside()
    {
        var orchardBoundary = CreatePolygon(106.0, 10.0, 106.5, 10.5);
        var insideZone = CreatePolygon(106.1, 10.1, 106.2, 10.2);
        var outsideZone = CreatePolygon(106.4, 10.4, 106.6, 10.6);

        var passResult = Zone.ValidateWithinOrchard(insideZone, orchardBoundary);
        var failResult = Zone.ValidateWithinOrchard(outsideZone, orchardBoundary);
        var nullBoundaryResult = Zone.ValidateWithinOrchard(insideZone, null);

        Assert.Multiple(() =>
        {
            Assert.That(passResult.IsSuccess, Is.True);
            Assert.That(failResult.IsFailure, Is.True);
            Assert.That(failResult.Error, Is.EqualTo(ZoneErrors.NotWithinOrchardBoundary));
            Assert.That(nullBoundaryResult.IsFailure, Is.True);
            Assert.That(nullBoundaryResult.Error, Is.EqualTo(ZoneErrors.NotWithinOrchardBoundary));
        });
    }

    [Test]
    public void Zone_ValidateNoOverlap_ShouldDetectOverlappingPolygons()
    {
        var zone1 = CreatePolygon(106.0, 10.0, 106.2, 10.2);
        var separateZone = CreatePolygon(106.3, 10.3, 106.4, 10.4);
        var overlappingZone = CreatePolygon(106.1, 10.1, 106.25, 10.25);

        var passResult = Zone.ValidateNoOverlap(separateZone, [zone1]);
        var failResult = Zone.ValidateNoOverlap(overlappingZone, [zone1]);

        Assert.Multiple(() =>
        {
            Assert.That(passResult.IsSuccess, Is.True);
            Assert.That(failResult.IsFailure, Is.True);
            Assert.That(failResult.Error, Is.EqualTo(ZoneErrors.OverlapsWithExistingZone));
        });
    }

    [Test]
    public void PlantingRow_Create_WithValidParameters_ShouldInitializeCorrectly()
    {
        var zoneId = Guid.NewGuid();
        var line = CreateLineString(106.05, 10.05, 106.08, 10.08);

        var row = PlantingRow.Create(zoneId, "  row-01  ", "  Hàng Cam 1  ", line);

        Assert.Multiple(() =>
        {
            Assert.That(row.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(row.ZoneId, Is.EqualTo(zoneId));
            Assert.That(row.RowCode, Is.EqualTo("ROW-01"));
            Assert.That(row.RowName, Is.EqualTo("Hàng Cam 1"));
            Assert.That(row.RowLineGeometry, Is.EqualTo(line));
            Assert.That(row.Positions, Is.Empty);
        });
    }

    [Test]
    public void PlantingRow_Create_WithEmptyLineGeometry_ShouldThrowArgumentException()
    {
        var zoneId = Guid.NewGuid();
        var emptyLine = _geometryFactory.CreateLineString([]);

        Assert.Throws<ArgumentException>(() => PlantingRow.Create(zoneId, "R01", "Row 1", emptyLine));
    }

    [Test]
    public void PlantingRow_ValidateWithinZone_ShouldPassWhenCoveredAndFailWhenOutside()
    {
        var zonePoly = CreatePolygon(106.0, 10.0, 106.2, 10.2);
        var insideLine = CreateLineString(106.05, 10.05, 106.15, 10.15);
        var outsideLine = CreateLineString(106.05, 10.05, 106.25, 10.25);

        var passResult = PlantingRow.ValidateWithinZone(insideLine, zonePoly);
        var failResult = PlantingRow.ValidateWithinZone(outsideLine, zonePoly);

        Assert.Multiple(() =>
        {
            Assert.That(passResult.IsSuccess, Is.True);
            Assert.That(failResult.IsFailure, Is.True);
            Assert.That(failResult.Error, Is.EqualTo(PlantingRowErrors.NotWithinZonePolygon));
        });
    }

    [Test]
    public void PlantPosition_Create_WithValidParameters_ShouldInitializeCorrectly()
    {
        var rowId = Guid.NewGuid();
        var point = CreatePoint(106.06, 10.06);

        var position = PlantPosition.Create(rowId, 1, point);

        Assert.Multiple(() =>
        {
            Assert.That(position.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(position.PlantingRowId, Is.EqualTo(rowId));
            Assert.That(position.PositionCode, Is.EqualTo(1));
            Assert.That(position.Coordinates, Is.EqualTo(point));
            Assert.That(position.Plants, Is.Empty);
            Assert.That(position.HasPlants, Is.False);
        });
    }

    [Test]
    public void PlantPosition_Create_WithZeroOrNegativePositionCode_ShouldThrowArgumentOutOfRangeException()
    {
        var rowId = Guid.NewGuid();
        var point = CreatePoint(106.06, 10.06);

        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => PlantPosition.Create(rowId, 0, point));
            Assert.Throws<ArgumentOutOfRangeException>(() => PlantPosition.Create(rowId, -1, point));
        });
    }

    [Test]
    public void PlantPosition_ValidateWithinZone_ShouldPassWhenInsideAndFailWhenOutside()
    {
        var zonePoly = CreatePolygon(106.0, 10.0, 106.2, 10.2);
        var insidePoint = CreatePoint(106.1, 10.1);
        var outsidePoint = CreatePoint(106.3, 10.3);

        var passResult = PlantPosition.ValidateWithinZone(insidePoint, zonePoly);
        var failResult = PlantPosition.ValidateWithinZone(outsidePoint, zonePoly);

        Assert.Multiple(() =>
        {
            Assert.That(passResult.IsSuccess, Is.True);
            Assert.That(failResult.IsFailure, Is.True);
            Assert.That(failResult.Error, Is.EqualTo(PlantPositionErrors.NotWithinZonePolygon));
        });
    }

    [Test]
    public void Zone_UpdatePolygon_WhenCoveringAllRows_ShouldSucceed()
    {
        var zone = Zone.Create(Guid.NewGuid(), "ZN-01", "Zone 1", CreatePolygon(106.0, 10.0, 106.5, 10.5));
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Row 1", CreateLineString(106.1, 10.1, 106.3, 10.3));
        zone.AddPlantingRow(row);

        var largerPoly = CreatePolygon(105.9, 9.9, 106.6, 10.6);
        var result = zone.UpdatePolygon(largerPoly);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(zone.ZonePolygon, Is.EqualTo(largerPoly));
        });
    }

    [Test]
    public void Zone_UpdatePolygon_WhenNotCoveringAllRows_ShouldFailPerTC02()
    {
        var zone = Zone.Create(Guid.NewGuid(), "ZN-01", "Zone 1", CreatePolygon(106.0, 10.0, 106.5, 10.5));
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Row 1", CreateLineString(106.1, 10.1, 106.4, 10.4));
        zone.AddPlantingRow(row);

        // Smaller polygon that does not cover the entire row
        var smallPoly = CreatePolygon(106.0, 10.0, 106.2, 10.2);
        var result = zone.UpdatePolygon(smallPoly);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(ZoneErrors.DoesNotContainAllPlantingRows));
        });
    }

    [Test]
    public void Zone_CanDelete_WhenHasRows_ShouldFailPerTC03()
    {
        var zone = Zone.Create(Guid.NewGuid(), "ZN-01", "Zone 1", CreatePolygon(106.0, 10.0, 106.5, 10.5));
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Row 1", CreateLineString(106.1, 10.1, 106.3, 10.3));
        zone.AddPlantingRow(row);

        var result = zone.CanDelete();

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(ZoneErrors.CannotDeleteWithRows));
        });
    }

    [Test]
    public void Zone_CanDelete_WhenNoRows_ShouldSucceed()
    {
        var zone = Zone.Create(Guid.NewGuid(), "ZN-01", "Zone 1", CreatePolygon(106.0, 10.0, 106.5, 10.5));

        var result = zone.CanDelete();

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public void PlantingRow_CanDelete_WhenHasPositions_ShouldFailPerTC05()
    {
        var row = PlantingRow.Create(Guid.NewGuid(), "ROW-01", "Row 1", CreateLineString(106.1, 10.1, 106.3, 10.3));
        var position = PlantPosition.Create(row.Id, 1, CreatePoint(106.15, 10.15));
        row.AddPosition(position);

        var result = row.CanDelete();

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.CannotDeleteWithPositions));
        });
    }

    [Test]
    public void PlantingRow_CanDelete_WhenNoPositions_ShouldSucceed()
    {
        var row = PlantingRow.Create(Guid.NewGuid(), "ROW-01", "Row 1", CreateLineString(106.1, 10.1, 106.3, 10.3));

        var result = row.CanDelete();

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public void PlantingRow_UpdateGeometry_Scenarios_ShouldEnforceInvariantsPerTC05()
    {
        var row = PlantingRow.Create(Guid.NewGuid(), "ROW-01", "Row 1", CreateLineString(106.1, 10.1, 106.3, 10.3));
        var validNewLine = CreateLineString(106.15, 10.15, 106.35, 10.35);

        var successResult = row.UpdateGeometry(validNewLine);
        Assert.Multiple(() =>
        {
            Assert.That(successResult.IsSuccess, Is.True);
            Assert.That(row.RowLineGeometry, Is.EqualTo(validNewLine));
        });

        // Empty line geometry
        var emptyLine = _geometryFactory.CreateLineString([]);
        var emptyResult = row.UpdateGeometry(emptyLine);
        Assert.Multiple(() =>
        {
            Assert.That(emptyResult.IsFailure, Is.True);
            Assert.That(emptyResult.Error, Is.EqualTo(PlantingRowErrors.InvalidGeometry));
        });

        // Invalid SRID
        var invalidSridLine = CreateLineString(106.1, 10.1, 106.3, 10.3, _srid3857Factory);
        var invalidSridResult = row.UpdateGeometry(invalidSridLine);
        Assert.Multiple(() =>
        {
            Assert.That(invalidSridResult.IsFailure, Is.True);
            Assert.That(invalidSridResult.Error, Is.EqualTo(PlantingRowErrors.InvalidSrid));
        });
    }
}
