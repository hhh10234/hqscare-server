using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Orchards.Common;

[TestFixture]
public class PlantPositionLayoutCalculatorTests
{
    private static readonly GeometryFactory Factory = new(new PrecisionModel(), 4326);
    private static readonly IReadOnlyList<DetachedPlantPosition> EmptyDetached = [];

    private static Polygon CreateSquarePolygon(double minX, double minY, double maxX, double maxY) =>
        Factory.CreatePolygon([
            new Coordinate(minX, minY),
            new Coordinate(maxX, minY),
            new Coordinate(maxX, maxY),
            new Coordinate(minX, maxY),
            new Coordinate(minX, minY)
        ]);

    [Test]
    public void ProjectWithMaxMeasure_WhenProjectionTies_ShouldSelectMaximumMeasure()
    {
        // LineString forming a U-shape:
        // Seg 0: (0, 0) to (10, 0), length = 10
        // Seg 1: (10, 0) to (10, 10), length = 10
        // Seg 2: (10, 10) to (0, 10), length = 10
        // Total length = 30
        var line = Factory.CreateLineString([
            new Coordinate(0, 0),
            new Coordinate(10, 0),
            new Coordinate(10, 10),
            new Coordinate(0, 10)
        ]);

        // Target point (5, 5) is equidistant to Seg 0 (at (5, 0), dist = 5) and Seg 2 (at (5, 10), dist = 5)
        // Measure on Seg 0 = 5.0
        // Measure on Seg 2 = 10 + 10 + (10 - 5) = 25.0
        var targetPt = new Coordinate(5, 5);

        var maxMeasure = PlantPositionLayoutCalculator.ProjectWithMaxMeasure(line, targetPt);

        // TC36-04 requirement: Tie-break selects maximum measure along row
        Assert.That(maxMeasure, Is.EqualTo(25.0).Within(1e-9));
    }

    [Test]
    public void ProjectWithMaxMeasure_WhenNearButNotEqual_ShouldSelectStrictlyClosestSegment()
    {
        // Fixture: line (0,0)->(1,0)->(1,5e-8)->(0,5e-8), targetPt (0.5,0)
        // Seg 0: (0,0)->(1,0), dist^2 = 0, measure = 0.5
        // Seg 2: (1,5e-8)->(0,5e-8), dist^2 = 2.5e-15 > 0, measure ~ 1.50000005
        // Strict nearest projection must choose Seg 0 (measure = 0.5) and NOT treat 2.5e-15 as a tie.
        var line = Factory.CreateLineString([
            new Coordinate(0, 0),
            new Coordinate(1, 0),
            new Coordinate(1, 5e-8),
            new Coordinate(0, 5e-8)
        ]);
        var targetPt = new Coordinate(0.5, 0);

        var measure = PlantPositionLayoutCalculator.ProjectWithMaxMeasure(line, targetPt);

        Assert.That(measure, Is.EqualTo(0.5).Within(1e-9));
    }

    [Test]
    public void ProjectWithMaxMeasure_WhenCancellationRequested_ThrowsOperationCanceledException()
    {
        var line = Factory.CreateLineString([
            new Coordinate(0, 0),
            new Coordinate(10, 0)
        ]);
        var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            PlantPositionLayoutCalculator.ProjectWithMaxMeasure(line, new Coordinate(5, 0), cts.Token));
    }

    [Test]
    public void Calculate_GenerateMode_WhenCountLessThanExisting_ReturnsSurplusPositionIds()
    {
        var row = Factory.CreateLineString([new Coordinate(0, 0), new Coordinate(10, 0)]);
        var zone = CreateSquarePolygon(-1, -1, 11, 11);

        var p1 = Guid.NewGuid();
        var p2 = Guid.NewGuid();
        var p3 = Guid.NewGuid();
        var existing = new List<DetachedPlantPosition>
        {
            new(p1, 1, Factory.CreatePoint(new Coordinate(0, 0)), new byte[8], false),
            new(p2, 2, Factory.CreatePoint(new Coordinate(5, 0)), new byte[8], false),
            new(p3, 3, Factory.CreatePoint(new Coordinate(10, 0)), new byte[8], false)
        };

        // N = 2 < M = 3
        var result = PlantPositionLayoutCalculator.Calculate("Generate", 2, row, zone, existing);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Positions, Has.Count.EqualTo(2));
            Assert.That(result.Value.Positions[0].ExistingPositionId, Is.EqualTo(p1));
            Assert.That(result.Value.Positions[1].ExistingPositionId, Is.EqualTo(p2));
            Assert.That(result.Value.SurplusPositionIds, Is.EqualTo((Guid[])[p3]));
        });
    }

    [Test]
    public void Calculate_GenerateMode_WhenSinglePlant_PlacedAtMidpoint()
    {
        var row = Factory.CreateLineString([new Coordinate(0, 0), new Coordinate(10, 0)]);
        var zone = CreateSquarePolygon(-1, -1, 11, 11);

        var result = PlantPositionLayoutCalculator.Calculate("Generate", 1, row, zone, EmptyDetached);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Positions, Has.Count.EqualTo(1));
            var pos = result.Value.Positions[0];
            Assert.That(pos.PositionCode, Is.EqualTo(1));
            Assert.That(pos.Coordinates.X, Is.EqualTo(5.0).Within(1e-9));
            Assert.That(pos.Coordinates.Y, Is.EqualTo(0.0).Within(1e-9));
            Assert.That(pos.MeasureAlongRow, Is.EqualTo(5.0).Within(1e-9));
            Assert.That(pos.ExpectedAction, Is.EqualTo("Create"));
        });
    }

    [Test]
    public void Calculate_GenerateMode_WhenMultiplePlants_SpacedEqually()
    {
        var row = Factory.CreateLineString([new Coordinate(0, 0), new Coordinate(10, 0)]);
        var zone = CreateSquarePolygon(-1, -1, 11, 11);

        var result = PlantPositionLayoutCalculator.Calculate("Generate", 3, row, zone, EmptyDetached);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Positions, Has.Count.EqualTo(3));
            Assert.That(result.Value.Positions[0].Coordinates.X, Is.EqualTo(0.0).Within(1e-9));
            Assert.That(result.Value.Positions[1].Coordinates.X, Is.EqualTo(5.0).Within(1e-9));
            Assert.That(result.Value.Positions[2].Coordinates.X, Is.EqualTo(10.0).Within(1e-9));
        });
    }

    [Test]
    public void Calculate_AppendMode_WhenKIs1_AppendsAtRowEnd()
    {
        var row = Factory.CreateLineString([new Coordinate(0, 0), new Coordinate(10, 0)]);
        var zone = CreateSquarePolygon(-1, -1, 11, 11);

        var existing = new List<DetachedPlantPosition>
        {
            new(Guid.NewGuid(), 1, Factory.CreatePoint(new Coordinate(5, 0)), new byte[8], false)
        };

        var result = PlantPositionLayoutCalculator.Calculate("Append", 1, row, zone, existing);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Positions, Has.Count.EqualTo(2));
            Assert.That(result.Value.Positions[0].ExpectedAction, Is.EqualTo("Unchanged"));
            Assert.That(result.Value.Positions[1].ExpectedAction, Is.EqualTo("Create"));
            Assert.That(result.Value.Positions[1].PositionCode, Is.EqualTo(2));
            Assert.That(result.Value.Positions[1].Coordinates.X, Is.EqualTo(10.0).Within(1e-9));
            Assert.That(result.Value.Positions[1].Coordinates.Y, Is.EqualTo(0.0).Within(1e-9));
        });
    }

    [Test]
    public void Calculate_AppendMode_WhenLastPositionAtRowEnd_ReturnsRowLengthExhausted()
    {
        var row = Factory.CreateLineString([new Coordinate(0, 0), new Coordinate(10, 0)]);
        var zone = CreateSquarePolygon(-1, -1, 11, 11);

        var existing = new List<DetachedPlantPosition>
        {
            new(Guid.NewGuid(), 1, Factory.CreatePoint(new Coordinate(10, 0)), new byte[8], false)
        };

        var result = PlantPositionLayoutCalculator.Calculate("Append", 1, row, zone, existing);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantPositionErrors.RowLengthExhausted.Code));
        });
    }

    [Test]
    public void Calculate_AppendMode_ProjectionTieBreaksToMaxMeasureForContinuation()
    {
        // U-shaped row line of length 30: (0,0) -> (10,0) -> (10,10) -> (0,10)
        var row = Factory.CreateLineString([
            new Coordinate(0, 0),
            new Coordinate(10, 0),
            new Coordinate(10, 10),
            new Coordinate(0, 10)
        ]);
        var zone = CreateSquarePolygon(-5, -5, 15, 15);

        // Position placed at (5, 5), equidistant to Seg 0 (measure 5) and Seg 2 (measure 25)
        var existing = new List<DetachedPlantPosition>
        {
            new(Guid.NewGuid(), 1, Factory.CreatePoint(new Coordinate(5, 5)), new byte[8], false)
        };

        var result = PlantPositionLayoutCalculator.Calculate("Append", 1, row, zone, existing);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Positions, Has.Count.EqualTo(2));
            // New position must continue from measure 25 to 30, so appended position is at end (0, 10)
            var appended = result.Value.Positions[1];
            Assert.That(appended.ExpectedAction, Is.EqualTo("Create"));
            Assert.That(appended.Coordinates.X, Is.EqualTo(0.0).Within(1e-9));
            Assert.That(appended.Coordinates.Y, Is.EqualTo(10.0).Within(1e-9));
            Assert.That(appended.MeasureAlongRow, Is.EqualTo(30.0).Within(1e-9));
        });
    }

    [Test]
    public void Calculate_WhenCandidateOutsideZonePolygon_ReturnsNotWithinZonePolygon()
    {
        // Row line extends outside zone
        var row = Factory.CreateLineString([new Coordinate(0, 0), new Coordinate(20, 0)]);
        // Zone only covers up to X=10
        var zone = CreateSquarePolygon(-1, -1, 10, 10);

        var result = PlantPositionLayoutCalculator.Calculate("Generate", 2, row, zone, EmptyDetached);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(PlantPositionErrors.NotWithinZonePolygon.Code));
        });
    }

    [Test]
    public void Calculate_WhenCancellationRequested_ThrowsOperationCanceledException()
    {
        var row = Factory.CreateLineString([new Coordinate(0, 0), new Coordinate(10, 0)]);
        var zone = CreateSquarePolygon(-1, -1, 11, 11);
        var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            PlantPositionLayoutCalculator.Calculate("Generate", 5, row, zone, EmptyDetached, cts.Token));
    }
}
