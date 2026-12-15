using GeographicLib;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using Point = NetTopologySuite.Geometries.Point;

namespace HQSCare.Infrastructure.Services;

public sealed class GeodeticDistanceCalculator : IGeodeticDistanceCalculator
{
    public const int MaxPrimitiveCallsDefault = 60_000;
    public const int MaxIterationsDefault = 25_000;
    public const int MaxQueueEntriesDefault = 4_096;
    public const int MaxDepthDefault = 64;
    public const int NoProgressLimitDefault = 10;
    public const double TargetGap = 0.02; // 2 * epsilon_target (0.01m target accuracy)
    public const double DeltaAllowance = 1e-5; // 10^-5m allowance
    public static readonly TimeSpan DefaultTimebox = TimeSpan.FromSeconds(10.0);

    internal const double StrictFarDistanceThresholdMeters = 2.0;
    internal static bool EvaluateIsFar(double distanceMeters) => distanceMeters > StrictFarDistanceThresholdMeters;

    internal static PlantPositionDistanceResult CreatePositionResult(
        Guid positionId,
        int positionCode,
        Point coordinates,
        double dHat)
    {
        return new PlantPositionDistanceResult(
            positionId,
            positionCode,
            coordinates,
            dHat,
            EvaluateIsFar(dHat));
    }

    internal static Func<LineString, IReadOnlyList<(Guid PositionId, int PositionCode, Point Coordinates)>, CalculatorBudgets, CancellationTokenSource, CancellationToken, Result<IReadOnlyList<PlantPositionDistanceResult>>>? ComputeRunnerSeam { get; set; }

    public Task<Result<IReadOnlyList<PlantPositionDistanceResult>>> CalculateDistancesAsync(
        LineString rowLineGeometry,
        IReadOnlyList<(Guid PositionId, int PositionCode, Point Coordinates)> positions,
        CancellationToken ct = default)
    {
        return CalculateDistancesWithBudgetsAsync(rowLineGeometry, positions, CalculatorBudgets.Default, ct);
    }

    internal static async Task<Result<IReadOnlyList<PlantPositionDistanceResult>>> CalculateDistancesWithBudgetsAsync(
        LineString rowLineGeometry,
        IReadOnlyList<(Guid PositionId, int PositionCode, Point Coordinates)> positions,
        CalculatorBudgets budgets,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        if (positions.Count == 0)
        {
            return Result.Success<IReadOnlyList<PlantPositionDistanceResult>>([]);
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        if (budgets.Timebox.HasValue)
        {
            cts.CancelAfter(budgets.Timebox.Value);
        }

        var combinedToken = cts.Token;

        try
        {
            var runner = ComputeRunnerSeam;
            Result<IReadOnlyList<PlantPositionDistanceResult>> result;
            if (runner != null)
            {
                result = await Task.Run(() => runner(rowLineGeometry, positions, budgets, cts, ct), ct);
            }
            else
            {
                result = await Task.Run(() => ComputeInternal(rowLineGeometry, positions, budgets, combinedToken, ct), ct);
            }

            ct.ThrowIfCancellationRequested();
            return result;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && cts.IsCancellationRequested)
        {
            // Internal timebox expired without external cancellation -> whole-request Failure
            return Result.Failure<IReadOnlyList<PlantPositionDistanceResult>>(PlantingRowErrors.DistanceCalculationFailed);
        }
    }

    internal static Result<IReadOnlyList<PlantPositionDistanceResult>> ComputeInternal(
        LineString line,
        IReadOnlyList<(Guid PositionId, int PositionCode, Point Coordinates)> positions,
        CalculatorBudgets budgets,
        CancellationToken combinedToken,
        CancellationToken externalToken)
    {
        CheckCancellation(combinedToken, externalToken);

        var segmentsResult = BuildSegments(line, combinedToken, externalToken);
        if (segmentsResult.IsFailure || segmentsResult.Value.Count == 0)
        {
            return Result.Failure<IReadOnlyList<PlantPositionDistanceResult>>(PlantingRowErrors.DistanceCalculationFailed);
        }

        var segments = segmentsResult.Value;
        var results = new List<PlantPositionDistanceResult>(positions.Count);
        int cumulativeCalls = 0;
        int cumulativeIterations = 0;

        foreach (var pos in positions)
        {
            CheckCancellation(combinedToken, externalToken);

            var p = new GeoPoint(pos.Coordinates.X, pos.Coordinates.Y);
            var solveResult = SolvePositionDistance(
                p,
                segments,
                ref cumulativeCalls,
                ref cumulativeIterations,
                budgets,
                combinedToken,
                externalToken);

            if (solveResult.IsFailure)
            {
                return Result.Failure<IReadOnlyList<PlantPositionDistanceResult>>(solveResult.Error);
            }

            double dHat = solveResult.Value;

            results.Add(CreatePositionResult(
                pos.PositionId,
                pos.PositionCode,
                pos.Coordinates,
                dHat));
        }

        CheckCancellation(combinedToken, externalToken);
        return Result.Success<IReadOnlyList<PlantPositionDistanceResult>>(results);
    }

    internal static Result<double> SolvePositionDistance(
        GeoPoint p,
        IReadOnlyList<CalculatorSegment> segments,
        ref int cumulativeCalls,
        ref int cumulativeIterations,
        CalculatorBudgets budgets,
        CancellationToken combinedToken,
        CancellationToken externalToken)
    {
        if (!double.IsFinite(p.Latitude) || !double.IsFinite(p.Longitude))
        {
            return Result.Failure<double>(PlantingRowErrors.DistanceCalculationFailed);
        }

        double ubBest = double.MaxValue;
        var priorityQueue = new PriorityQueue<CalculatorInterval, double>();

        // Step 1: Initialization over segments
        for (int k = 0; k < segments.Count; k++)
        {
            CheckCancellation(combinedToken, externalToken);

            if (cumulativeCalls + 1 > budgets.MaxPrimitiveCalls)
            {
                return Result.Failure<double>(PlantingRowErrors.DistanceCalculationFailed);
            }

            var seg = segments[k];
            cumulativeCalls++;

            CalculatorInterval interval;
            if (seg.Lspeed <= 0.0)
            {
                Geodesic.WGS84.Inverse(p.Latitude, p.Longitude, seg.A.Latitude, seg.A.Longitude, out double d);
                if (!double.IsFinite(d) || d < 0.0)
                {
                    return Result.Failure<double>(PlantingRowErrors.DistanceCalculationFailed);
                }

                double lb = Math.Max(0.0, d - DeltaAllowance);
                double ub = d + DeltaAllowance;
                if (!double.IsFinite(lb) || !double.IsFinite(ub))
                {
                    return Result.Failure<double>(PlantingRowErrors.DistanceCalculationFailed);
                }

                interval = new CalculatorInterval
                {
                    SegmentIndex = k,
                    Ta = 0.0,
                    Tb = 1.0,
                    Depth = 0,
                    LowerBound = lb,
                    UpperBound = ub,
                    MidpointDistance = d
                };
            }
            else
            {
                double midLon = seg.A.Longitude + 0.5 * (seg.B.Longitude - seg.A.Longitude);
                double midLat = seg.A.Latitude + 0.5 * (seg.B.Latitude - seg.A.Latitude);
                if (!double.IsFinite(midLon) || !double.IsFinite(midLat))
                {
                    return Result.Failure<double>(PlantingRowErrors.DistanceCalculationFailed);
                }

                Geodesic.WGS84.Inverse(p.Latitude, p.Longitude, midLat, midLon, out double dm);
                if (!double.IsFinite(dm) || dm < 0.0)
                {
                    return Result.Failure<double>(PlantingRowErrors.DistanceCalculationFailed);
                }

                double lb = Math.Max(0.0, dm - seg.Lspeed * 0.5 - DeltaAllowance);
                double ub = dm + DeltaAllowance;
                if (!double.IsFinite(lb) || !double.IsFinite(ub))
                {
                    return Result.Failure<double>(PlantingRowErrors.DistanceCalculationFailed);
                }

                interval = new CalculatorInterval
                {
                    SegmentIndex = k,
                    Ta = 0.0,
                    Tb = 1.0,
                    Depth = 0,
                    LowerBound = lb,
                    UpperBound = ub,
                    MidpointDistance = dm
                };
            }

            if (interval.UpperBound < ubBest)
            {
                ubBest = interval.UpperBound;
            }

            if (priorityQueue.Count + 1 > budgets.MaxQueueEntries)
            {
                return Result.Failure<double>(PlantingRowErrors.DistanceCalculationFailed);
            }

            priorityQueue.Enqueue(interval, interval.LowerBound);
        }

        PruneQueue(priorityQueue, ubBest);

        var detector = new CandidateC1DetectorState();

        // Step 2: Branch-and-bound loop
        while (priorityQueue.Count > 0)
        {
            CheckCancellation(combinedToken, externalToken);

            PruneQueue(priorityQueue, ubBest);
            if (priorityQueue.Count == 0)
            {
                break;
            }

            double lbGlobal = priorityQueue.Peek().LowerBound;
            double currentGap = ubBest - lbGlobal;
            if (!double.IsFinite(lbGlobal) || !double.IsFinite(currentGap))
            {
                return Result.Failure<double>(PlantingRowErrors.DistanceCalculationFailed);
            }

            if (currentGap <= TargetGap)
            {
                double est = 0.5 * (lbGlobal + ubBest);
                if (!double.IsFinite(est) || est < 0.0)
                {
                    return Result.Failure<double>(PlantingRowErrors.DistanceCalculationFailed);
                }

                return Result.Success(est);
            }

            if (cumulativeIterations + 1 > budgets.MaxIterations)
            {
                return Result.Failure<double>(PlantingRowErrors.DistanceCalculationFailed);
            }

            cumulativeIterations++;

            // Progress detection
            var currentTop = priorityQueue.Peek();
            int currentTopDepth = currentTop.Depth;
            double currentTopLb = currentTop.LowerBound;
            int zeroLbCount = 0;
            foreach (var item in priorityQueue.UnorderedItems)
            {
                if (item.Element.LowerBound == 0.0)
                {
                    zeroLbCount++;
                }
            }

            detector.EvaluateProgress(
                currentGap,
                currentTopDepth,
                currentTopLb,
                zeroLbCount,
                budgets.NoProgressLimit,
                out bool shouldTerminate);

            if (shouldTerminate)
            {
                return Result.Failure<double>(PlantingRowErrors.DistanceCalculationFailed);
            }

            var current = priorityQueue.Dequeue();

            if (current.Depth >= budgets.MaxDepth)
            {
                return Result.Failure<double>(PlantingRowErrors.DistanceCalculationFailed);
            }

            var seg = segments[current.SegmentIndex];
            if (seg.Lspeed <= 0.0)
            {
                continue;
            }

            if (cumulativeCalls + 2 > budgets.MaxPrimitiveCalls)
            {
                return Result.Failure<double>(PlantingRowErrors.DistanceCalculationFailed);
            }

            if (priorityQueue.Count + 2 > budgets.MaxQueueEntries)
            {
                return Result.Failure<double>(PlantingRowErrors.DistanceCalculationFailed);
            }

            double tm = current.Tm;
            if (!double.IsFinite(tm) || tm <= current.Ta || tm >= current.Tb)
            {
                return Result.Failure<double>(PlantingRowErrors.DistanceCalculationFailed);
            }

            cumulativeCalls += 2;

            var c1Result = CreateChild(p, seg, current.SegmentIndex, current.Ta, tm, current.Depth + 1);
            if (c1Result.IsFailure)
            {
                return Result.Failure<double>(c1Result.Error);
            }

            var c1 = c1Result.Value;

            var c2Result = CreateChild(p, seg, current.SegmentIndex, tm, current.Tb, current.Depth + 1);
            if (c2Result.IsFailure)
            {
                return Result.Failure<double>(c2Result.Error);
            }

            var c2 = c2Result.Value;

            if (c1.UpperBound < ubBest)
            {
                ubBest = c1.UpperBound;
            }

            if (c2.UpperBound < ubBest)
            {
                ubBest = c2.UpperBound;
            }

            if (c1.LowerBound <= ubBest)
            {
                priorityQueue.Enqueue(c1, c1.LowerBound);
            }

            if (c2.LowerBound <= ubBest)
            {
                priorityQueue.Enqueue(c2, c2.LowerBound);
            }
        }

        return Result.Failure<double>(PlantingRowErrors.DistanceCalculationFailed);
    }

    private static void PruneQueue(PriorityQueue<CalculatorInterval, double> pq, double ubBest)
    {
        while (pq.Count > 0 && pq.Peek().LowerBound > ubBest)
        {
            pq.Dequeue();
        }
    }

    internal static Result<CalculatorInterval> CreateChild(
        GeoPoint p,
        CalculatorSegment seg,
        int segIdx,
        double ta,
        double tb,
        int depth)
    {
        double tm = (ta + tb) * 0.5;
        if (!double.IsFinite(tm) || tm <= ta || tm >= tb)
        {
            return Result.Failure<CalculatorInterval>(PlantingRowErrors.DistanceCalculationFailed);
        }

        double radius = (tb - ta) * 0.5;
        if (!double.IsFinite(radius) || radius <= 0.0)
        {
            return Result.Failure<CalculatorInterval>(PlantingRowErrors.DistanceCalculationFailed);
        }

        double lon = seg.A.Longitude + tm * (seg.B.Longitude - seg.A.Longitude);
        double lat = seg.A.Latitude + tm * (seg.B.Latitude - seg.A.Latitude);

        if (!double.IsFinite(lon) || !double.IsFinite(lat))
        {
            return Result.Failure<CalculatorInterval>(PlantingRowErrors.DistanceCalculationFailed);
        }

        Geodesic.WGS84.Inverse(p.Latitude, p.Longitude, lat, lon, out double dm);
        if (!double.IsFinite(dm) || dm < 0.0)
        {
            return Result.Failure<CalculatorInterval>(PlantingRowErrors.DistanceCalculationFailed);
        }

        double lb = Math.Max(0.0, dm - seg.Lspeed * radius - DeltaAllowance);
        double ub = dm + DeltaAllowance;

        if (!double.IsFinite(lb) || !double.IsFinite(ub))
        {
            return Result.Failure<CalculatorInterval>(PlantingRowErrors.DistanceCalculationFailed);
        }

        return Result.Success(new CalculatorInterval
        {
            SegmentIndex = segIdx,
            Ta = ta,
            Tb = tb,
            Depth = depth,
            LowerBound = lb,
            UpperBound = ub,
            MidpointDistance = dm
        });
    }

    internal static void CheckCancellation(CancellationToken combinedToken, CancellationToken externalToken)
    {
        externalToken.ThrowIfCancellationRequested();
        combinedToken.ThrowIfCancellationRequested();
    }

    private static Result<List<CalculatorSegment>> BuildSegments(
        LineString line,
        CancellationToken combinedToken,
        CancellationToken externalToken)
    {
        var result = new List<CalculatorSegment>(line.NumPoints - 1);
        for (int i = 0; i < line.NumPoints - 1; i++)
        {
            CheckCancellation(combinedToken, externalToken);

            var p1 = line.GetCoordinateN(i);
            var p2 = line.GetCoordinateN(i + 1);

            if (!double.IsFinite(p1.X) || !double.IsFinite(p1.Y) ||
                !double.IsFinite(p2.X) || !double.IsFinite(p2.Y))
            {
                return Result.Failure<List<CalculatorSegment>>(PlantingRowErrors.DistanceCalculationFailed);
            }

            var a = new GeoPoint(p1.X, p1.Y);
            var b = new GeoPoint(p2.X, p2.Y);

            var seg = CalculatorSegment.Create(a, b);
            if (!double.IsFinite(seg.Lspeed) || seg.Lspeed < 0.0)
            {
                return Result.Failure<List<CalculatorSegment>>(PlantingRowErrors.DistanceCalculationFailed);
            }

            result.Add(seg);
        }

        return Result.Success(result);
    }

    internal sealed record CalculatorBudgets(
        int MaxPrimitiveCalls = MaxPrimitiveCallsDefault,
        int MaxIterations = MaxIterationsDefault,
        int MaxQueueEntries = MaxQueueEntriesDefault,
        int MaxDepth = MaxDepthDefault,
        int NoProgressLimit = NoProgressLimitDefault,
        TimeSpan? Timebox = null)
    {
        public static readonly CalculatorBudgets Default = new(Timebox: DefaultTimebox);
    }

    internal sealed record GeoPoint(double Longitude, double Latitude);

    internal sealed record CalculatorSegment(GeoPoint A, GeoPoint B, double Lspeed)
    {
        private const double SemiMajorA = 6378137.0; // WGS84 a
        private const double FlatteningF = 1.0 / 298.257223563;
        private const double SemiMinorB = SemiMajorA * (1.0 - FlatteningF);
        private const double MaxMeridianRadius = (SemiMajorA * SemiMajorA) / SemiMinorB;

        public static CalculatorSegment Create(GeoPoint a, GeoPoint b)
        {
            double lSpeed = ComputeLspeed(a, b);
            return new CalculatorSegment(a, b, lSpeed);
        }

        private static double ComputeLspeed(GeoPoint a, GeoPoint b)
        {
            double dLatDeg = Math.Abs(b.Latitude - a.Latitude);
            double dLonDeg = Math.Abs(b.Longitude - a.Longitude);

            if (dLatDeg < 1e-12 && dLonDeg < 1e-12)
            {
                return 0.0;
            }

            double dPhiRad = dLatDeg * Math.PI / 180.0;
            double dLambdaRad = dLonDeg * Math.PI / 180.0;

            double termLat = MaxMeridianRadius * dPhiRad;
            double termLon = SemiMajorA * dLambdaRad;

            double speed = Math.Sqrt(termLat * termLat + termLon * termLon);
            return Math.Max(0.0, speed);
        }
    }

    internal sealed class CalculatorInterval
    {
        public int SegmentIndex { get; set; }
        public double Ta { get; set; }
        public double Tb { get; set; }
        public int Depth { get; set; }
        public double LowerBound { get; set; }
        public double UpperBound { get; set; }
        public double MidpointDistance { get; set; }
        public double Tm => (Ta + Tb) * 0.5;
    }

    private sealed class CandidateC1DetectorState
    {
        public double PrevGap { get; set; } = double.MaxValue;
        public int PrevTopDepth { get; set; } = -1;
        public double PrevTopLb { get; set; } = double.MinValue;
        public int PrevZeroLbCount { get; set; } = int.MaxValue;
        public int NoProgressStreak { get; set; }

        public bool EvaluateProgress(
            double currentGap,
            int currentTopDepth,
            double currentTopLb,
            int zeroLbCount,
            int noProgressLimit,
            out bool shouldTerminate)
        {
            bool hasProgress = (currentGap < PrevGap - 1e-7)
                || (currentTopDepth > PrevTopDepth)
                || (currentTopLb > PrevTopLb + 1e-6)
                || (zeroLbCount < PrevZeroLbCount);

            if (hasProgress)
            {
                NoProgressStreak = 0;
                PrevGap = currentGap;
                PrevTopDepth = currentTopDepth;
                PrevTopLb = currentTopLb;
                PrevZeroLbCount = zeroLbCount;
                shouldTerminate = false;
                return true;
            }
            else
            {
                NoProgressStreak++;
                shouldTerminate = NoProgressStreak >= noProgressLimit;
                return false;
            }
        }
    }
}
