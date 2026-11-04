using GeographicLib;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Services;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class GeodeticDistanceCalculatorTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private readonly GeodeticDistanceCalculator _calculator = new();

    [Test]
    public async Task CalculateDistances_WhenPositionsEmpty_ShouldReturnEmptyListImmediately()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);

        var result = await _calculator.CalculateDistancesAsync(line, []);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.Empty);
        });
    }

    [Test]
    public async Task CalculateDistances_WhenPointIsOnLine_ShouldComputeNearZeroDistanceAndNotFar()
    {
        // Line from (105.72, 10.02) to (105.74, 10.02) along parallel
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.02)
        ]);

        var midpoint = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.02));
        var posId = Guid.NewGuid();

        var result = await _calculator.CalculateDistancesAsync(line, [(posId, 1, midpoint)]);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Has.Count.EqualTo(1));
            var item = result.Value[0];
            Assert.That(item.PositionId, Is.EqualTo(posId));
            Assert.That(item.PositionCode, Is.EqualTo(1));
            Assert.That(item.DistanceMeters, Is.LessThan(0.01));
            Assert.That(item.IsFar, Is.False);
        });
    }

    [Test]
    public void EvaluateIsFar_StrictThresholdTwoMeters_ShouldMatchBoundaryMatrix()
    {
        // Strict comparator: isFar = distance > 2.0
        // 1.95m   -> false (within 2m)
        // 2.0m    -> false (exact threshold: NOT strictly greater, must be false!)
        // 2.0001m -> true  (strictly greater by 0.1mm)
        // 2.05m   -> true  (far)
        Assert.Multiple(() =>
        {
            Assert.That(GeodeticDistanceCalculator.EvaluateIsFar(1.95), Is.False);
            Assert.That(GeodeticDistanceCalculator.EvaluateIsFar(2.0), Is.False,
                "2.0m must evaluate to false under strict comparator d > 2.0. If changed to d >= 2.0, this assertion fails.");
            Assert.That(GeodeticDistanceCalculator.EvaluateIsFar(2.0001), Is.True);
            Assert.That(GeodeticDistanceCalculator.EvaluateIsFar(2.05), Is.True);
        });
    }

    [Test]
    public void CreatePositionResult_StrictThresholdTwoMeters_ShouldSetIsFarCorrectly()
    {
        var posId = Guid.NewGuid();
        var point = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.03));

        var res195 = GeodeticDistanceCalculator.CreatePositionResult(posId, 1, point, 1.95);
        var res200 = GeodeticDistanceCalculator.CreatePositionResult(posId, 2, point, 2.0);
        var res20001 = GeodeticDistanceCalculator.CreatePositionResult(posId, 3, point, 2.0001);
        var res205 = GeodeticDistanceCalculator.CreatePositionResult(posId, 4, point, 2.05);

        Assert.Multiple(() =>
        {
            Assert.That(res195.IsFar, Is.False);
            Assert.That(res200.IsFar, Is.False, "Position at exactly 2.0m must have IsFar = false under strict threshold d > 2.0");
            Assert.That(res20001.IsFar, Is.True);
            Assert.That(res205.IsFar, Is.True);
        });
    }

    [Test]
    public async Task CalculateDistances_WhenPointIsFarFromLine_ShouldMarkAsFar()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.02)
        ]);

        // Shift latitude by ~0.0001 deg (~11 meters)
        var farPoint = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.0201));
        var posId = Guid.NewGuid();

        var result = await _calculator.CalculateDistancesAsync(line, [(posId, 2, farPoint)]);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Has.Count.EqualTo(1));
            var item = result.Value[0];
            Assert.That(item.PositionId, Is.EqualTo(posId));
            Assert.That(item.PositionCode, Is.EqualTo(2));
            Assert.That(item.DistanceMeters, Is.GreaterThan(2.0));
            Assert.That(item.IsFar, Is.True);
        });
    }

    [Test]
    public async Task CalculateDistances_WhenPointIsCloseWithinTwoMeters_ShouldMarkAsNotFar()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.02)
        ]);

        // Shift latitude by ~0.00001 deg (~1.1 meters)
        var nearPoint = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.02001));
        var posId = Guid.NewGuid();

        var result = await _calculator.CalculateDistancesAsync(line, [(posId, 3, nearPoint)]);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Has.Count.EqualTo(1));
            var item = result.Value[0];
            Assert.That(item.PositionId, Is.EqualTo(posId));
            Assert.That(item.PositionCode, Is.EqualTo(3));
            Assert.That(item.DistanceMeters, Is.LessThanOrEqualTo(2.0));
            Assert.That(item.IsFar, Is.False);
        });
    }

    [Test]
    public async Task CalculateDistances_WithMultiSegmentLine_ShouldFindDistanceToClosestSegment()
    {
        // 2-segment line: (105.72, 10.02) -> (105.73, 10.02) -> (105.73, 10.03)
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.73, 10.02),
            new Coordinate(105.73, 10.03)
        ]);

        // Point near vertical segment
        var point = GeometryFactory.CreatePoint(new Coordinate(105.73001, 10.025));
        var posId = Guid.NewGuid();

        var result = await _calculator.CalculateDistancesAsync(line, [(posId, 4, point)]);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Has.Count.EqualTo(1));
            var item = result.Value[0];
            Assert.That(item.DistanceMeters, Is.LessThan(2.0));
            Assert.That(item.IsFar, Is.False);
        });
    }

    [Test]
    public void CalculateDistances_WhenExternalTokenCancelled_ShouldThrowOperationCanceledException()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.02)
        ]);

        var point = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.02));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await _calculator.CalculateDistancesAsync(line, [(Guid.NewGuid(), 1, point)], cts.Token));
    }

    [Test]
    public async Task CalculateDistances_BenchmarkAccuracy_ShouldBeWithinTargetAccuracyGap()
    {
        // Line on equator: (105.0, 0.0) -> (106.0, 0.0)
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.0, 0.0),
            new Coordinate(106.0, 0.0)
        ]);

        // Point at (105.5, 0.0001) ~ 11.057m north of equator
        var point = GeometryFactory.CreatePoint(new Coordinate(105.5, 0.0001));
        var posId = Guid.NewGuid();

        Geodesic.WGS84.Inverse(0.0001, 105.5, 0.0, 105.5, out double trueDistance);

        var result = await _calculator.CalculateDistancesAsync(line, [(posId, 10, point)]);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Has.Count.EqualTo(1));
            var dHat = result.Value[0].DistanceMeters;
            Assert.That(Math.Abs(dHat - trueDistance), Is.LessThan(0.01));
        });
    }

    [Test]
    public async Task CalculateDistances_WhenDatelineCrossingWithOppositeSigns_ShouldFollowRawLinearCoordinateInterpolationNotShortArc()
    {
        // Segment crossing the antimeridian with opposite signs:
        // A = (+179.90, 10.00), B = (-179.90, 10.00)
        // Under RAW linear coordinate interpolation Q(t) = A + t(B - A):
        // Midpoint at t = 0.5 is (179.90 - 179.90, 10.00) = (0.00, 10.00) at Greenwich!
        var line = GeometryFactory.CreateLineString([
            new Coordinate(179.90, 10.00),
            new Coordinate(-179.90, 10.00)
        ]);

        // Point near Greenwich meridian (0.0, 10.0001) ~ 11m north of the raw midpoint (0.0, 10.0)
        var nearGreenwichPoint = GeometryFactory.CreatePoint(new Coordinate(0.00, 10.0001));
        Geodesic.WGS84.Inverse(10.0001, 0.0, 10.0, 0.0, out double expectedGreenwichDist);

        var resultGreenwich = await _calculator.CalculateDistancesAsync(line, [(Guid.NewGuid(), 11, nearGreenwichPoint)]);

        // Verify that under RAW coordinate interpolation, the midpoint t = 0.5 passes through lon 0 (Greenwich)
        // rather than wrapping short-arc across the antimeridian (lon 180)
        var seg = GeodeticDistanceCalculator.CalculatorSegment.Create(
            new GeodeticDistanceCalculator.GeoPoint(179.90, 10.00),
            new GeodeticDistanceCalculator.GeoPoint(-179.90, 10.00));
        var midLon = seg.A.Longitude + 0.5 * (seg.B.Longitude - seg.A.Longitude);
        var midLat = seg.A.Latitude + 0.5 * (seg.B.Latitude - seg.A.Latitude);

        // Geodesic distance from midpoint (lon 0, lat 10) to antimeridian (lon 180, lat 10) is ~20,000 km (> 1,000,000m)
        Geodesic.WGS84.Inverse(midLat, midLon, 10.00, 180.00, out double distMidToAntimeridian);

        Assert.Multiple(() =>
        {
            Assert.That(resultGreenwich.IsSuccess, Is.True);
            Assert.That(resultGreenwich.Value, Has.Count.EqualTo(1));
            // Verifies 1cm accuracy to raw line midpoint at Greenwich
            Assert.That(Math.Abs(resultGreenwich.Value[0].DistanceMeters - expectedGreenwichDist), Is.LessThan(0.01));

            // Verifies that RAW interpolation placed midpoint at lon 0, giving > 1,000,000m to antimeridian (lon 180)
            Assert.That(Math.Abs(midLon), Is.LessThan(1e-9));
            Assert.That(Math.Abs(midLat - 10.00), Is.LessThan(1e-9));
            Assert.That(distMidToAntimeridian, Is.GreaterThan(1_000_000.0));
        });
    }

    [Test]
    public async Task CalculateDistances_WhenSegmentIsDegenerate_ShouldComputePointToPointDistance()
    {
        // Segment with length 0 (identical start and end coordinates)
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.72, 10.02)
        ]);

        var point = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.02));
        var posId = Guid.NewGuid();

        Geodesic.WGS84.Inverse(10.02, 105.73, 10.02, 105.72, out double trueDistance);

        var result = await _calculator.CalculateDistancesAsync(line, [(posId, 12, point)]);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Has.Count.EqualTo(1));
            var dHat = result.Value[0].DistanceMeters;
            Assert.That(Math.Abs(dHat - trueDistance), Is.LessThan(0.01));
        });
    }

    [Test]
    public async Task CalculateDistances_WhenClosestPointIsAtEndpoints_ShouldComputeCorrectGeodesicDistance()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.02)
        ]);

        // Point strictly past endpoint A (105.71 < 105.72)
        var pointA = GeometryFactory.CreatePoint(new Coordinate(105.71, 10.02));
        Geodesic.WGS84.Inverse(10.02, 105.71, 10.02, 105.72, out double expectedA);

        // Point strictly past endpoint B (105.75 > 105.74)
        var pointB = GeometryFactory.CreatePoint(new Coordinate(105.75, 10.02));
        Geodesic.WGS84.Inverse(10.02, 105.75, 10.02, 105.74, out double expectedB);

        var resultA = await _calculator.CalculateDistancesAsync(line, [(Guid.NewGuid(), 13, pointA)]);
        var resultB = await _calculator.CalculateDistancesAsync(line, [(Guid.NewGuid(), 14, pointB)]);

        Assert.Multiple(() =>
        {
            Assert.That(resultA.IsSuccess, Is.True);
            Assert.That(Math.Abs(resultA.Value[0].DistanceMeters - expectedA), Is.LessThan(0.01));

            Assert.That(resultB.IsSuccess, Is.True);
            Assert.That(Math.Abs(resultB.Value[0].DistanceMeters - expectedB), Is.LessThan(0.01));
        });
    }

    [Test]
    public async Task CalculateDistances_WhenNearPoles_ShouldHandleCoordinatesAccurately()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(10.000, 89.900),
            new Coordinate(10.000, 89.901)
        ]);

        var point = GeometryFactory.CreatePoint(new Coordinate(10.001, 89.9005));
        var posId = Guid.NewGuid();

        // Closest point on line (lon = 10.000) from (89.9005, 10.001) is (89.9005, 10.000)
        Geodesic.WGS84.Inverse(89.9005, 10.001, 89.9005, 10.000, out double trueDistance);

        var result = await _calculator.CalculateDistancesAsync(line, [(posId, 15, point)]);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Has.Count.EqualTo(1));
            Assert.That(double.IsFinite(result.Value[0].DistanceMeters), Is.True);
            Assert.That(Math.Abs(result.Value[0].DistanceMeters - trueDistance), Is.LessThan(0.01));
        });
    }

    [Test]
    public async Task CalculateDistancesWithBudgets_WhenMaxPrimitiveCallsExceeded_ShouldReturnDistanceCalculationFailed()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var point = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.035));
        var budgets = GeodeticDistanceCalculator.CalculatorBudgets.Default with { MaxPrimitiveCalls = 0 };

        var result = await GeodeticDistanceCalculator.CalculateDistancesWithBudgetsAsync(line, [(Guid.NewGuid(), 16, point)], budgets);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.DistanceCalculationFailed));
        });
    }

    [Test]
    public async Task CalculateDistancesWithBudgets_WhenMaxIterationsExceeded_ShouldReturnDistanceCalculationFailed()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var point = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.035));
        var budgets = GeodeticDistanceCalculator.CalculatorBudgets.Default with { MaxIterations = 0 };

        var result = await GeodeticDistanceCalculator.CalculateDistancesWithBudgetsAsync(line, [(Guid.NewGuid(), 17, point)], budgets);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.DistanceCalculationFailed));
        });
    }

    [Test]
    public async Task CalculateDistancesWithBudgets_WhenMaxQueueEntriesExceeded_ShouldReturnDistanceCalculationFailed()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.73, 10.03),
            new Coordinate(105.74, 10.04)
        ]);
        var point = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.03));
        var budgets = GeodeticDistanceCalculator.CalculatorBudgets.Default with { MaxQueueEntries = 1 };

        var result = await GeodeticDistanceCalculator.CalculateDistancesWithBudgetsAsync(line, [(Guid.NewGuid(), 18, point)], budgets);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.DistanceCalculationFailed));
        });
    }

    [Test]
    public async Task CalculateDistancesWithBudgets_WhenMaxDepthExceeded_ShouldReturnDistanceCalculationFailed()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var point = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.035));
        var budgets = GeodeticDistanceCalculator.CalculatorBudgets.Default with { MaxDepth = 0 };

        var result = await GeodeticDistanceCalculator.CalculateDistancesWithBudgetsAsync(line, [(Guid.NewGuid(), 19, point)], budgets);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.DistanceCalculationFailed));
        });
    }

    [Test]
    public async Task CalculateDistancesWithBudgets_WhenNoProgressLimitExceeded_ShouldReturnDistanceCalculationFailed()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.0, 10.0),
            new Coordinate(105.2, 10.0),
            new Coordinate(105.4, 10.0)
        ]);
        var point = GeometryFactory.CreatePoint(new Coordinate(105.1, 10.01));
        var budgets = GeodeticDistanceCalculator.CalculatorBudgets.Default with { NoProgressLimit = 1 };

        var result = await GeodeticDistanceCalculator.CalculateDistancesWithBudgetsAsync(line, [(Guid.NewGuid(), 20, point)], budgets);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.DistanceCalculationFailed));
        });
    }

    [Test]
    public async Task CalculateDistancesWithBudgets_WhenInternalTimeboxExpiresMidFlightWithoutExternalCancel_ShouldReturnDistanceCalculationFailed()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var point = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.035));
        var budgets = GeodeticDistanceCalculator.CalculatorBudgets.Default;

        try
        {
            GeodeticDistanceCalculator.ComputeRunnerSeam = (l, pos, b, internalCts, ext) =>
            {
                // Simulate internal timebox expiration mid-flight by genuinely cancelling internal CTS
                internalCts.Cancel();

                Assert.Multiple(() =>
                {
                    Assert.That(internalCts.IsCancellationRequested, Is.True, "Internal CTS must be cancelled");
                    Assert.That(ext.IsCancellationRequested, Is.False, "External token must not be cancelled");
                });

                GeodeticDistanceCalculator.CheckCancellation(internalCts.Token, ext);
                return Result.Success<IReadOnlyList<PlantPositionDistanceResult>>([]);
            };

            var result = await GeodeticDistanceCalculator.CalculateDistancesWithBudgetsAsync(
                line, [(Guid.NewGuid(), 21, point)], budgets, CancellationToken.None);

            Assert.Multiple(() =>
            {
                Assert.That(result.IsFailure, Is.True);
                Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.DistanceCalculationFailed));
            });
        }
        finally
        {
            GeodeticDistanceCalculator.ComputeRunnerSeam = null;
        }
    }

    [Test]
    public void CalculateDistancesWithBudgets_WhenBothTokensCancelledMidFlight_ExternalCancellationTakesPrecedence()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var point = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.035));
        var budgets = GeodeticDistanceCalculator.CalculatorBudgets.Default;
        using var externalCts = new CancellationTokenSource();

        try
        {
            GeodeticDistanceCalculator.ComputeRunnerSeam = (l, pos, b, internalCts, ext) =>
            {
                // Both internal timeout and external cancellation occur simultaneously mid-flight
                internalCts.Cancel();
                externalCts.Cancel();

                Assert.Multiple(() =>
                {
                    Assert.That(internalCts.IsCancellationRequested, Is.True, "Internal CTS must be cancelled");
                    Assert.That(ext.IsCancellationRequested, Is.True, "External token must be cancelled");
                });

                GeodeticDistanceCalculator.CheckCancellation(internalCts.Token, ext);
                return Result.Success<IReadOnlyList<PlantPositionDistanceResult>>([]);
            };

            Assert.ThrowsAsync<OperationCanceledException>(async () =>
                await GeodeticDistanceCalculator.CalculateDistancesWithBudgetsAsync(
                    line, [(Guid.NewGuid(), 22, point)], budgets, externalCts.Token));
        }
        finally
        {
            GeodeticDistanceCalculator.ComputeRunnerSeam = null;
        }
    }

    [Test]
    public void CalculateDistancesWithBudgets_WhenExternalCancelledBeforeHandoff_ShouldThrowOperationCanceledException()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var point = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.035));
        var budgets = GeodeticDistanceCalculator.CalculatorBudgets.Default;
        using var externalCts = new CancellationTokenSource();

        try
        {
            GeodeticDistanceCalculator.ComputeRunnerSeam = (l, pos, b, internalCts, ext) =>
            {
                // Computation finishes, but external cancel arrives before handoff
                externalCts.Cancel();
                return Result.Success<IReadOnlyList<PlantPositionDistanceResult>>([
                    new PlantPositionDistanceResult(Guid.NewGuid(), 1, point, 0.5, false)
                ]);
            };

            Assert.ThrowsAsync<OperationCanceledException>(async () =>
                await GeodeticDistanceCalculator.CalculateDistancesWithBudgetsAsync(
                    line, [(Guid.NewGuid(), 22, point)], budgets, externalCts.Token));
        }
        finally
        {
            GeodeticDistanceCalculator.ComputeRunnerSeam = null;
        }
    }

    [Test]
    public async Task CalculateDistancesWithBudgets_WhenMultiplePositionsShareBudget_ShouldAccumulateCallsAndFailWhenCumulativeBudgetExceeded()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var p1 = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.035));
        var p2 = GeometryFactory.CreatePoint(new Coordinate(105.725, 10.025));

        // Measure primitive calls used by each individual position
        int calls1 = 0;
        int iters1 = 0;
        var segs = new[] {
            GeodeticDistanceCalculator.CalculatorSegment.Create(
                new GeodeticDistanceCalculator.GeoPoint(105.72, 10.02),
                new GeodeticDistanceCalculator.GeoPoint(105.74, 10.04))
        };
        var r1 = GeodeticDistanceCalculator.SolvePositionDistance(
            new GeodeticDistanceCalculator.GeoPoint(105.73, 10.035),
            segs,
            ref calls1,
            ref iters1,
            GeodeticDistanceCalculator.CalculatorBudgets.Default,
            CancellationToken.None,
            CancellationToken.None);

        int calls2 = 0;
        int iters2 = 0;
        var r2 = GeodeticDistanceCalculator.SolvePositionDistance(
            new GeodeticDistanceCalculator.GeoPoint(105.725, 10.025),
            segs,
            ref calls2,
            ref iters2,
            GeodeticDistanceCalculator.CalculatorBudgets.Default,
            CancellationToken.None,
            CancellationToken.None);

        Assert.That(r1.IsSuccess, Is.True);
        Assert.That(r2.IsSuccess, Is.True);
        Assert.That(calls1, Is.GreaterThan(0));
        Assert.That(calls2, Is.GreaterThan(0));

        // Configure shared budget sufficient for segment initialization (1 call) + max single position calls, but insufficient for cumulative calls (p1 + p2)
        int tightCalls = 1 + Math.Max(calls1, calls2);
        var tightBudgets = GeodeticDistanceCalculator.CalculatorBudgets.Default with { MaxPrimitiveCalls = tightCalls };

        // Control assertions: Each position alone succeeds under the tight call budget
        var singleResult1 = await GeodeticDistanceCalculator.CalculateDistancesWithBudgetsAsync(
            line,
            [(Guid.NewGuid(), 1, p1)],
            tightBudgets);
        Assert.That(singleResult1.IsSuccess, Is.True, "Control: Position 1 alone must succeed under tight call budget");

        var singleResult2 = await GeodeticDistanceCalculator.CalculateDistancesWithBudgetsAsync(
            line,
            [(Guid.NewGuid(), 2, p2)],
            tightBudgets);
        Assert.That(singleResult2.IsSuccess, Is.True, "Control: Position 2 alone must succeed under tight call budget");

        // Combined positions must exceed cumulative call budget and fail with DistanceCalculationFailed
        var multiResult = await GeodeticDistanceCalculator.CalculateDistancesWithBudgetsAsync(
            line,
            [(Guid.NewGuid(), 1, p1), (Guid.NewGuid(), 2, p2)],
            tightBudgets);

        Assert.Multiple(() =>
        {
            Assert.That(multiResult.IsFailure, Is.True, "Combined positions must exceed cumulative call budget");
            Assert.That(multiResult.Error, Is.EqualTo(PlantingRowErrors.DistanceCalculationFailed));
        });
    }

    [Test]
    public async Task CalculateDistancesWithBudgets_WhenMultiplePositionsShareBudget_ShouldAccumulateIterationsAndFailWhenCumulativeBudgetExceeded()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var p1 = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.035));
        var p2 = GeometryFactory.CreatePoint(new Coordinate(105.725, 10.025));

        int calls1 = 0;
        int iters1 = 0;
        var segs = new[] {
            GeodeticDistanceCalculator.CalculatorSegment.Create(
                new GeodeticDistanceCalculator.GeoPoint(105.72, 10.02),
                new GeodeticDistanceCalculator.GeoPoint(105.74, 10.04))
        };
        var r1 = GeodeticDistanceCalculator.SolvePositionDistance(
            new GeodeticDistanceCalculator.GeoPoint(105.73, 10.035),
            segs,
            ref calls1,
            ref iters1,
            GeodeticDistanceCalculator.CalculatorBudgets.Default,
            CancellationToken.None,
            CancellationToken.None);

        int calls2 = 0;
        int iters2 = 0;
        var r2 = GeodeticDistanceCalculator.SolvePositionDistance(
            new GeodeticDistanceCalculator.GeoPoint(105.725, 10.025),
            segs,
            ref calls2,
            ref iters2,
            GeodeticDistanceCalculator.CalculatorBudgets.Default,
            CancellationToken.None,
            CancellationToken.None);

        Assert.That(r1.IsSuccess, Is.True);
        Assert.That(r2.IsSuccess, Is.True);
        Assert.That(iters1, Is.GreaterThan(0));
        Assert.That(iters2, Is.GreaterThan(0));

        // Configure shared budget sufficient for either position alone, but insufficient for cumulative iterations
        int tightIterations = Math.Max(iters1, iters2);
        var tightBudgets = GeodeticDistanceCalculator.CalculatorBudgets.Default with { MaxIterations = tightIterations };

        // Control assertions: Each position alone succeeds under the tight iteration budget
        var singleResult1 = await GeodeticDistanceCalculator.CalculateDistancesWithBudgetsAsync(
            line,
            [(Guid.NewGuid(), 1, p1)],
            tightBudgets);
        Assert.That(singleResult1.IsSuccess, Is.True, "Control: Position 1 alone must succeed under tight iteration budget");

        var singleResult2 = await GeodeticDistanceCalculator.CalculateDistancesWithBudgetsAsync(
            line,
            [(Guid.NewGuid(), 2, p2)],
            tightBudgets);
        Assert.That(singleResult2.IsSuccess, Is.True, "Control: Position 2 alone must succeed under tight iteration budget");

        // Combined positions must exceed cumulative iteration budget and fail with DistanceCalculationFailed
        var multiResult = await GeodeticDistanceCalculator.CalculateDistancesWithBudgetsAsync(
            line,
            [(Guid.NewGuid(), 1, p1), (Guid.NewGuid(), 2, p2)],
            tightBudgets);

        Assert.Multiple(() =>
        {
            Assert.That(multiResult.IsFailure, Is.True, "Combined positions must exceed cumulative iteration budget");
            Assert.That(multiResult.Error, Is.EqualTo(PlantingRowErrors.DistanceCalculationFailed));
        });
    }

    [Test]
    public async Task CalculateDistancesWithBudgets_WhenSegmentInitializationExceedsBudget_ShouldFailImmediately()
    {
        // 3-segment line requires 3 initialization calls
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.70, 10.00),
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04),
            new Coordinate(105.76, 10.06)
        ]);
        var p = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.03));

        // Budget with only 2 calls cannot even initialize 3 segments
        var budgets = GeodeticDistanceCalculator.CalculatorBudgets.Default with { MaxPrimitiveCalls = 2 };
        var result = await GeodeticDistanceCalculator.CalculateDistancesWithBudgetsAsync(line, [(Guid.NewGuid(), 1, p)], budgets);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.DistanceCalculationFailed));
        });
    }

    [Test]
    public async Task CalculateDistancesWithBudgets_WhenQueueCapacityExceeded_ShouldReturnDistanceCalculationFailed()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var point = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.035));

        // Queue limit of 2 will be exceeded when the initial interval splits into 2 children (count 0 + 2 = 2, next split 1 + 2 = 3 > 2)
        var budgets = GeodeticDistanceCalculator.CalculatorBudgets.Default with { MaxQueueEntries = 2 };
        var result = await GeodeticDistanceCalculator.CalculateDistancesWithBudgetsAsync(line, [(Guid.NewGuid(), 1, point)], budgets);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.DistanceCalculationFailed));
        });
    }

    [Test]
    public async Task CalculateDistances_WhenCoordinatesAreNotFinite_ShouldReturnDistanceCalculationFailed()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(double.NaN, 10.04)
        ]);
        var point = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.03));

        var result = await _calculator.CalculateDistancesAsync(line, [(Guid.NewGuid(), 23, point)]);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.DistanceCalculationFailed));
        });
    }

    [Test]
    public async Task CalculateDistances_WhenPositionCoordinatesAreNotFinite_ShouldReturnDistanceCalculationFailed()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var point = GeometryFactory.CreatePoint(new Coordinate(double.NaN, 10.03));

        var result = await _calculator.CalculateDistancesAsync(line, [(Guid.NewGuid(), 24, point)]);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.DistanceCalculationFailed));
        });
    }

    [Test]
    public void CreateChild_WhenMidpointDoesNotAdvanceOnDegenerateInterval_ShouldReturnDistanceCalculationFailed()
    {
        var p = new GeodeticDistanceCalculator.GeoPoint(105.73, 10.03);
        var seg = GeodeticDistanceCalculator.CalculatorSegment.Create(
            new GeodeticDistanceCalculator.GeoPoint(105.72, 10.02),
            new GeodeticDistanceCalculator.GeoPoint(105.74, 10.04));

        // Finite parameters: When ta == tb, midpoint tm = (ta + tb) * 0.5 equals ta, failing the tm > ta guard
        var result = GeodeticDistanceCalculator.CreateChild(p, seg, 0, 0.5, 0.5, 1);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.DistanceCalculationFailed));
        });
    }

    [Test]
    public void CreateChild_WhenIntervalSpanIsSmallerThanMachineEpsilon_MidpointDoesNotAdvanceAndFails()
    {
        var p = new GeodeticDistanceCalculator.GeoPoint(105.73, 10.03);
        var seg = GeodeticDistanceCalculator.CalculatorSegment.Create(
            new GeodeticDistanceCalculator.GeoPoint(105.72, 10.02),
            new GeodeticDistanceCalculator.GeoPoint(105.74, 10.04));

        double ta = 0.5;
        double tb = Math.BitIncrement(ta);
        // Finite parameters: Under IEEE 754, (ta + tb) * 0.5 == ta, so tm <= ta is true and midpoint does not advance
        var result = GeodeticDistanceCalculator.CreateChild(p, seg, 0, ta, tb, 1);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(PlantingRowErrors.DistanceCalculationFailed));
        });
    }

    [Test]
    public void CalculatorBudgets_Default_ShouldHaveTenSecondsTimeboxAndProductionBudgets()
    {
        var defaultBudgets = GeodeticDistanceCalculator.CalculatorBudgets.Default;

        Assert.Multiple(() =>
        {
            Assert.That(defaultBudgets.Timebox.HasValue, Is.True);
            Assert.That(defaultBudgets.Timebox!.Value, Is.EqualTo(TimeSpan.FromSeconds(10.0)));
            Assert.That(defaultBudgets.Timebox.Value, Is.EqualTo(GeodeticDistanceCalculator.DefaultTimebox));
            Assert.That(defaultBudgets.MaxPrimitiveCalls, Is.EqualTo(60_000));
            Assert.That(defaultBudgets.MaxIterations, Is.EqualTo(25_000));
            Assert.That(defaultBudgets.MaxQueueEntries, Is.EqualTo(4_096));
            Assert.That(defaultBudgets.MaxDepth, Is.EqualTo(64));
            Assert.That(defaultBudgets.NoProgressLimit, Is.EqualTo(10));
        });
    }

    [Test]
    public async Task CalculateDistancesAsync_PublicWiring_ShouldExecuteSuccessfullyWithDefaultTimebox()
    {
        var line = GeometryFactory.CreateLineString([
            new Coordinate(105.72, 10.02),
            new Coordinate(105.74, 10.04)
        ]);
        var point = GeometryFactory.CreatePoint(new Coordinate(105.73, 10.035));
        var posId = Guid.NewGuid();

        var result = await _calculator.CalculateDistancesAsync(line, [(posId, 1, point)]);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Has.Count.EqualTo(1));
            Assert.That(result.Value[0].PositionId, Is.EqualTo(posId));
            Assert.That(result.Value[0].PositionCode, Is.EqualTo(1));
            Assert.That(result.Value[0].DistanceMeters, Is.GreaterThan(0.0));
        });
    }
}
