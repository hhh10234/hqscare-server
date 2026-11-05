using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class PlantPositionTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly GeometryFactory Srid3857Factory = new(new PrecisionModel(), 3857);

    [Test]
    public void PlantPosition_Create_WithValidParameters_ShouldInitializeCorrectly()
    {
        var rowId = Guid.NewGuid();
        var point = GeometryFactory.CreatePoint(new Coordinate(105.72, 10.02));

        var position = PlantPosition.Create(rowId, 1, point);

        Assert.Multiple(() =>
        {
            Assert.That(position.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(position.PlantingRowId, Is.EqualTo(rowId));
            Assert.That(position.PositionCode, Is.EqualTo(1));
            Assert.That(position.Coordinates, Is.EqualTo(point));
            Assert.That(position.HasPlants, Is.False);
            Assert.That(position.Plants, Is.Empty);
            Assert.That(position.RowVersion, Is.Empty);
        });
    }

    [Test]
    public void PlantPosition_Create_WithEmptyPlantingRowId_ShouldThrowArgumentException()
    {
        var point = GeometryFactory.CreatePoint(new Coordinate(105.72, 10.02));

        Assert.Throws<ArgumentException>(() =>
            PlantPosition.Create(Guid.Empty, 1, point));
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(-100)]
    public void PlantPosition_Create_WithNonPositivePositionCode_ShouldThrowArgumentOutOfRangeException(int invalidCode)
    {
        var rowId = Guid.NewGuid();
        var point = GeometryFactory.CreatePoint(new Coordinate(105.72, 10.02));

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PlantPosition.Create(rowId, invalidCode, point));
    }

    [Test]
    public void PlantPosition_Create_WithNullCoordinates_ShouldThrowArgumentNullException()
    {
        var rowId = Guid.NewGuid();

        Assert.Throws<ArgumentNullException>(() =>
            PlantPosition.Create(rowId, 1, null!));
    }

    [Test]
    public void PlantPosition_Create_WithNonWgs84Srid_ShouldThrowArgumentException()
    {
        var rowId = Guid.NewGuid();
        var nonWgs84Point = Srid3857Factory.CreatePoint(new Coordinate(1000000, 2000000));

        Assert.Throws<ArgumentException>(() =>
            PlantPosition.Create(rowId, 1, nonWgs84Point));
    }

    [Test]
    public void PlantPosition_Create_WithEmptyCoordinates_ShouldThrowArgumentException()
    {
        var rowId = Guid.NewGuid();
        var emptyPoint = GeometryFactory.CreatePoint();

        Assert.Throws<ArgumentException>(() =>
            PlantPosition.Create(rowId, 1, emptyPoint));
    }

    [Test]
    public void PlantPosition_UpdateCoordinates_WithValidPoint_ShouldUpdateAndReturnSuccess()
    {
        var rowId = Guid.NewGuid();
        var initialPoint = GeometryFactory.CreatePoint(new Coordinate(105.72, 10.02));
        var position = PlantPosition.Create(rowId, 1, initialPoint);

        var newPoint = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.03));
        var result = position.UpdateCoordinates(newPoint);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(position.Coordinates, Is.EqualTo(newPoint));
        });
    }

    [Test]
    public void PlantPosition_UpdateCoordinates_WithNullPoint_ShouldThrowArgumentNullException()
    {
        var rowId = Guid.NewGuid();
        var point = GeometryFactory.CreatePoint(new Coordinate(105.72, 10.02));
        var position = PlantPosition.Create(rowId, 1, point);

        Assert.Throws<ArgumentNullException>(() =>
            position.UpdateCoordinates(null!));
    }

    [Test]
    public void PlantPosition_UpdateCoordinates_WithInvalidSrid_ShouldReturnFailure()
    {
        var rowId = Guid.NewGuid();
        var point = GeometryFactory.CreatePoint(new Coordinate(105.72, 10.02));
        var position = PlantPosition.Create(rowId, 1, point);

        var nonWgs84Point = Srid3857Factory.CreatePoint(new Coordinate(1000000, 2000000));
        var result = position.UpdateCoordinates(nonWgs84Point);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantPositionErrors.InvalidSrid));
        });
    }

    [Test]
    public void PlantPosition_ValidateWithinZone_WhenPointInsideZone_ShouldReturnSuccess()
    {
        var polygon = GeometryFactory.CreatePolygon([
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        ]);

        var pointInside = GeometryFactory.CreatePoint(new Coordinate(105.75, 10.05));
        var result = PlantPosition.ValidateWithinZone(pointInside, polygon);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public void PlantPosition_ValidateWithinZone_WhenPointOutsideZone_ShouldReturnFailure()
    {
        var polygon = GeometryFactory.CreatePolygon([
            new Coordinate(105.70, 10.00),
            new Coordinate(105.80, 10.00),
            new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10),
            new Coordinate(105.70, 10.00)
        ]);

        var pointOutside = GeometryFactory.CreatePoint(new Coordinate(105.90, 10.20));
        var result = PlantPosition.ValidateWithinZone(pointOutside, polygon);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantPositionErrors.NotWithinZonePolygon));
        });
    }
}
