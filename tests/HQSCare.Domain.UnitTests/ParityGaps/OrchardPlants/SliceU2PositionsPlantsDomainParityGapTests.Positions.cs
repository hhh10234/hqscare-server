using System.Reflection;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.ParityGaps;

public sealed partial class SliceU2PositionsPlantsDomainParityGapTests
{
    // UT-PLP-001 gap: private PlantPosition() parameterless ctor via reflection & PlantingRow navigation property
    [Test]
    public void PlantPosition_PrivateParameterlessConstructorAndPlantingRowNavigation_ShouldInitializeCleanly()
    {
        var ctor = typeof(PlantPosition).GetConstructor(
            BindingFlags.Instance | BindingFlags.NonPublic,
            null,
            Type.EmptyTypes,
            null);

        Assert.That(ctor, Is.Not.Null);

        var blankPosition = ctor!.Invoke(null) as PlantPosition;
        Assert.That(blankPosition, Is.Not.Null);

        var rowId = Guid.NewGuid();
        var rowLine = _geometryFactory.CreateLineString([new Coordinate(105.72, 10.02), new Coordinate(105.75, 10.05)]);
        var row = PlantingRow.Create(Guid.NewGuid(), "Row 1", rowLine);
        var point = _geometryFactory.CreatePoint(new Coordinate(105.72, 10.02));
        var position = PlantPosition.Create(rowId, 1, point);

        Assert.That(blankPosition!.PlantingRow, Is.Null);
        Assert.That(position.PlantingRow, Is.Null);

        var navProp = typeof(PlantPosition).GetProperty(nameof(PlantPosition.PlantingRow));
        Assert.That(navProp, Is.Not.Null);
        navProp!.SetValue(position, row);

        Assert.Multiple(() =>
        {
            Assert.That(blankPosition.Id, Is.EqualTo(Guid.Empty));
            Assert.That(blankPosition.Plants, Is.Empty);
            Assert.That(blankPosition.HasPlants, Is.False);
            Assert.That(blankPosition.RowVersion, Is.Empty);
            Assert.That(position.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(position.PlantingRowId, Is.EqualTo(rowId));
            Assert.That(position.PositionCode, Is.EqualTo(1));
            Assert.That(position.Coordinates, Is.EqualTo(point));
            Assert.That(position.PlantingRow, Is.SameAs(row));
        });
    }

    // UT-PLP-005: Zone With Hole edge-touching acceptance (Covers) and interior hole rejection
    [Test]
    public void PlantPosition_ValidateWithinZoneWithHole_ShouldAcceptOuterEdgeAndRejectInteriorHole()
    {
        var zoneWithHole = CreateZoneWithHolePolygon();
        var outerEdgePoint = _geometryFactory.CreatePoint(new Coordinate(105.71, 10.02));
        var holeInteriorPoint = _geometryFactory.CreatePoint(new Coordinate(105.73, 10.03));

        var edgeResult = PlantPosition.ValidateWithinZone(outerEdgePoint, zoneWithHole);
        var holeResult = PlantPosition.ValidateWithinZone(holeInteriorPoint, zoneWithHole);

        Assert.Multiple(() =>
        {
            Assert.That(edgeResult.IsSuccess, Is.True);
            Assert.That(holeResult.IsFailure, Is.True);
            Assert.That(holeResult.Error, Is.EqualTo(PlantPositionErrors.NotWithinZonePolygon));
        });
    }

    // UT-PLP-006 gap: UpdateCoordinates(Point.Empty) returns PlantPosition.InvalidCoordinates without mutation
    [Test]
    public void PlantPosition_UpdateCoordinates_WithEmptyPointAndInvalidGuards_ShouldReturnExpectedFailures()
    {
        var initialPoint = _geometryFactory.CreatePoint(new Coordinate(105.72, 10.02));
        var position = PlantPosition.Create(Guid.NewGuid(), 1, initialPoint);
        var emptyWgs84Point = _geometryFactory.CreatePoint();
        var srid3857Factory = new GeometryFactory(new PrecisionModel(), 3857);
        var wrongSridPoint = srid3857Factory.CreatePoint(new Coordinate(100000, 200000));
        var outsidePoint = _geometryFactory.CreatePoint(new Coordinate(105.90, 10.20));

        var emptyResult = position.UpdateCoordinates(emptyWgs84Point);
        var sridResult = position.UpdateCoordinates(wrongSridPoint);
        var outsideResult = PlantPosition.ValidateWithinZone(outsidePoint, CreateSimpleZonePolygon());

        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentNullException>(() => position.UpdateCoordinates(null!));
            Assert.That(emptyResult.IsFailure, Is.True);
            Assert.That(emptyResult.Error, Is.EqualTo(PlantPositionErrors.InvalidCoordinates));
            Assert.That(sridResult.IsFailure, Is.True);
            Assert.That(sridResult.Error, Is.EqualTo(PlantPositionErrors.InvalidSrid));
            Assert.That(outsideResult.IsFailure, Is.True);
            Assert.That(outsideResult.Error, Is.EqualTo(PlantPositionErrors.NotWithinZonePolygon));
            Assert.That(position.Coordinates, Is.EqualTo(initialPoint));
        });
    }
}
