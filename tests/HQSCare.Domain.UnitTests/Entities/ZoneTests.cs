using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class ZoneTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly GeometryFactory Srid3857Factory = new(new PrecisionModel(), 3857);

    [Test]
    public void Zone_Create_WithValidParameters_ShouldInitializeCorrectly()
    {
        var orchardId = Guid.NewGuid();
        var coords = new[]
        {
            new Coordinate(105.72, 10.02),
            new Coordinate(105.75, 10.02),
            new Coordinate(105.75, 10.05),
            new Coordinate(105.72, 10.05),
            new Coordinate(105.72, 10.02)
        };
        var polygon = GeometryFactory.CreatePolygon(coords);

        var zone = Zone.Create(orchardId, "  zn-01  ", "  Khu A  ", polygon);

        Assert.Multiple(() =>
        {
            Assert.That(zone.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(zone.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(zone.ZoneCode, Is.EqualTo("ZN-01"));
            Assert.That(zone.ZoneName, Is.EqualTo("Khu A"));
            Assert.That(zone.ZonePolygon, Is.EqualTo(polygon));
            Assert.That(zone.PlantingRows, Is.Empty);
        });
    }

    [Test]
    public void Zone_Create_WithInvalidSrid_ShouldThrowArgumentException()
    {
        var orchardId = Guid.NewGuid();
        var coords = new[]
        {
            new Coordinate(105.72, 10.02),
            new Coordinate(105.75, 10.02),
            new Coordinate(105.75, 10.05),
            new Coordinate(105.72, 10.05),
            new Coordinate(105.72, 10.02)
        };
        var polygon3857 = Srid3857Factory.CreatePolygon(coords);

        Assert.Throws<ArgumentException>(() =>
            Zone.Create(orchardId, "ZN-02", "Khu B", polygon3857));
    }

    [Test]
    public void Zone_ValidateWithinOrchard_WhenInside_ShouldSucceed()
    {
        var boundaryCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        var boundary = GeometryFactory.CreatePolygon(boundaryCoords);

        var zoneCoords = new[]
        {
            new Coordinate(105.72, 10.02),
            new Coordinate(105.75, 10.02),
            new Coordinate(105.75, 10.05),
            new Coordinate(105.72, 10.05),
            new Coordinate(105.72, 10.02)
        };
        var zonePolygon = GeometryFactory.CreatePolygon(zoneCoords);

        var result = Zone.ValidateWithinOrchard(zonePolygon, boundary);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public void Zone_ValidateWithinOrchard_WhenOutside_ShouldReturnNotWithinOrchardBoundary()
    {
        var boundaryCoords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        };
        var boundary = GeometryFactory.CreatePolygon(boundaryCoords);

        var zoneCoords = new[]
        {
            new Coordinate(105.75, 10.05),
            new Coordinate(105.85, 10.05), // outside
            new Coordinate(105.85, 10.15),
            new Coordinate(105.75, 10.15),
            new Coordinate(105.75, 10.05)
        };
        var zonePolygon = GeometryFactory.CreatePolygon(zoneCoords);

        var result = Zone.ValidateWithinOrchard(zonePolygon, boundary);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.NotWithinOrchardBoundary.Code));
        });
    }

    [Test]
    public void Zone_ValidateNoOverlap_WhenOverlapping_ShouldReturnOverlapsWithExistingZone()
    {
        var zone1Coords = new[]
        {
            new Coordinate(105.70, 10.00),
            new Coordinate(105.75, 10.00),
            new Coordinate(105.75, 10.05),
            new Coordinate(105.70, 10.05),
            new Coordinate(105.70, 10.00)
        };
        var zone1 = GeometryFactory.CreatePolygon(zone1Coords);

        var zone2Coords = new[]
        {
            new Coordinate(105.74, 10.04), // overlaps zone1
            new Coordinate(105.78, 10.04),
            new Coordinate(105.78, 10.08),
            new Coordinate(105.74, 10.08),
            new Coordinate(105.74, 10.04)
        };
        var zone2 = GeometryFactory.CreatePolygon(zone2Coords);

        var result = Zone.ValidateNoOverlap(zone2, [zone1]);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ZoneErrors.OverlapsWithExistingZone.Code));
        });
    }

    [Test]
    public void Zone_CanDelete_WhenHasNoRows_ShouldSucceed()
    {
        var coords = new[]
        {
            new Coordinate(105.72, 10.02),
            new Coordinate(105.75, 10.02),
            new Coordinate(105.75, 10.05),
            new Coordinate(105.72, 10.05),
            new Coordinate(105.72, 10.02)
        };
        var polygon = GeometryFactory.CreatePolygon(coords);
        var zone = Zone.Create(Guid.NewGuid(), "ZN-03", "Khu C", polygon);

        var result = zone.CanDelete();

        Assert.That(result.IsSuccess, Is.True);
    }
}
