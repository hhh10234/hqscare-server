using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NetTopologySuite.LinearReferencing;

namespace HQSCare.Application.Features.Orchards.Common;

public sealed record DetachedPlantPosition(
    Guid Id,
    int PositionCode,
    Point Coordinates,
    byte[] RowVersion,
    bool HasPlant);

public sealed record CalculatedCandidatePosition(
    int PositionCode,
    Point Coordinates,
    double MeasureAlongRow,
    string ExpectedAction,
    Guid? ExistingPositionId);

public sealed record LayoutCalculationResult(
    IReadOnlyList<CalculatedCandidatePosition> Positions,
    IReadOnlyList<Guid> SurplusPositionIds,
    PlantPositionBoundingBoxDto BoundingBox);

public static class PlantPositionLayoutCalculator
{
    private static readonly GeometryFactory Factory = new(new PrecisionModel(), 4326);

    public static double ProjectWithMaxMeasure(LineString line, Coordinate targetPt, CancellationToken ct = default)
    {
        var coordinates = line.Coordinates;
        if (coordinates.Length < 2)
        {
            return 0.0;
        }

        var totalLength = line.Length;
        var minDistSq = double.MaxValue;
        var maxMeasure = 0.0;
        var cumulativeLength = 0.0;

        for (var i = 0; i < coordinates.Length - 1; i++)
        {
            ct.ThrowIfCancellationRequested();

            var p0 = coordinates[i];
            var p1 = coordinates[i + 1];

            var dx = p1.X - p0.X;
            var dy = p1.Y - p0.Y;
            var segLenSq = (dx * dx) + (dy * dy);
            var segLen = Math.Sqrt(segLenSq);

            double r;
            if (segLenSq <= 0.0)
            {
                r = 0.0;
            }
            else
            {
                r = (((targetPt.X - p0.X) * dx) + ((targetPt.Y - p0.Y) * dy)) / segLenSq;
                if (r < 0.0)
                {
                    r = 0.0;
                }
                else if (r > 1.0)
                {
                    r = 1.0;
                }
            }

            var projX = p0.X + (r * dx);
            var projY = p0.Y + (r * dy);
            var distSq = ((targetPt.X - projX) * (targetPt.X - projX)) + ((targetPt.Y - projY) * (targetPt.Y - projY));
            var measure = cumulativeLength + (r * segLen);

            if (distSq < minDistSq)
            {
                minDistSq = distSq;
                maxMeasure = measure;
            }
            else if (distSq == minDistSq)
            {
                if (measure > maxMeasure)
                {
                    maxMeasure = measure;
                }
            }

            cumulativeLength += segLen;
        }

        return Math.Min(maxMeasure, totalLength);
    }

    public static Result<LayoutCalculationResult> Calculate(
        string mode,
        int count,
        LineString rowLine,
        Polygon zonePolygon,
        IReadOnlyList<DetachedPlantPosition> existingPositions,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(rowLine);
        ArgumentNullException.ThrowIfNull(zonePolygon);
        ArgumentNullException.ThrowIfNull(existingPositions);

        if (string.Equals(mode, "Generate", StringComparison.OrdinalIgnoreCase))
        {
            return CalculateGenerate(rowLine, zonePolygon, count, existingPositions, ct);
        }

        if (string.Equals(mode, "Append", StringComparison.OrdinalIgnoreCase))
        {
            return CalculateAppend(rowLine, zonePolygon, count, existingPositions, ct);
        }

        return Result.Failure<LayoutCalculationResult>(
            Error.Validation(PlantPositionValidationCodes.ModeInvalid, "Configuration mode must be either 'Generate' or 'Append'."));
    }

    public static Result<LayoutCalculationResult> Calculate(
        string mode,
        int count,
        LineString rowLine,
        Polygon zonePolygon,
        IReadOnlyList<HQSCare.Domain.Entities.PlantPosition> existingPositions,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(existingPositions);
        var detached = existingPositions.Select(p => new DetachedPlantPosition(
            p.Id,
            p.PositionCode,
            p.Coordinates,
            p.RowVersion,
            false
        )).ToList();

        return Calculate(mode, count, rowLine, zonePolygon, detached, ct);
    }

    private static Result<LayoutCalculationResult> CalculateGenerate(
        LineString rowLine,
        Polygon zonePolygon,
        int n,
        IReadOnlyList<DetachedPlantPosition> existingPositions,
        CancellationToken ct = default)
    {
        var indexedLine = new LengthIndexedLine(rowLine);
        var length = rowLine.Length;
        if (length <= 0)
        {
            return Result.Failure<LayoutCalculationResult>(PlantPositionErrors.RowLengthExhausted);
        }

        var sortedExisting = existingPositions.OrderBy(p => p.PositionCode).ToList();
        var m = sortedExisting.Count;
        var maxExistingCode = m > 0 ? sortedExisting.Max(p => p.PositionCode) : 0;

        if (n < m)
        {
            return Result.Failure<LayoutCalculationResult>(PlantPositionErrors.ReductionNotSupported);
        }

        var candidates = new List<CalculatedCandidatePosition>(n);
        var surplusPositionIds = new List<Guid>();

        double minX = double.MaxValue, minY = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue;

        for (var i = 1; i <= n; i++)
        {
            ct.ThrowIfCancellationRequested();

            double s;
            if (n == 1)
            {
                s = 0.5 * length;
            }
            else
            {
                s = (i - 1) * (length / (n - 1));
            }

            var coord = indexedLine.ExtractPoint(s);
            var point = Factory.CreatePoint(coord);

            if (!zonePolygon.Covers(point))
            {
                return Result.Failure<LayoutCalculationResult>(PlantPositionErrors.NotWithinZonePolygon);
            }

            int positionCode;
            string action;
            Guid? existingId;

            if (m == 0)
            {
                positionCode = i;
                action = "Create";
                existingId = null;
            }
            else if (i <= m)
            {
                var existing = sortedExisting[i - 1];
                positionCode = existing.PositionCode;
                action = "InplaceUpdate";
                existingId = existing.Id;
            }
            else
            {
                try
                {
                    positionCode = checked(maxExistingCode + (i - m));
                }
                catch (OverflowException)
                {
                    return Result.Failure<LayoutCalculationResult>(
                        Error.Validation(PlantPositionValidationCodes.PositionCodeOverflow, "Position code integer overflow."));
                }

                action = "Create";
                existingId = null;
            }

            candidates.Add(new CalculatedCandidatePosition(
                positionCode,
                point,
                s,
                action,
                existingId));

            if (coord.X < minX)
            {
                minX = coord.X;
            }
            if (coord.X > maxX)
            {
                maxX = coord.X;
            }
            if (coord.Y < minY)
            {
                minY = coord.Y;
            }
            if (coord.Y > maxY)
            {
                maxY = coord.Y;
            }
        }

        var boundingBox = new PlantPositionBoundingBoxDto(minX, minY, maxX, maxY);
        return Result.Success(new LayoutCalculationResult(candidates, surplusPositionIds, boundingBox));
    }

    private static Result<LayoutCalculationResult> CalculateAppend(
        LineString rowLine,
        Polygon zonePolygon,
        int k,
        IReadOnlyList<DetachedPlantPosition> existingPositions,
        CancellationToken ct = default)
    {
        if (existingPositions.Count == 0)
        {
            return Result.Failure<LayoutCalculationResult>(
                Error.Validation(PlantPositionValidationCodes.AppendRequiresExistingPositions, "Append mode requires existing positions."));
        }

        var sortedExisting = existingPositions.OrderBy(p => p.PositionCode).ToList();
        var last = sortedExisting[^1];
        var maxExistingCode = last.PositionCode;

        var indexedLine = new LengthIndexedLine(rowLine);
        var length = rowLine.Length;

        var mLast = ProjectWithMaxMeasure(rowLine, last.Coordinates.Coordinate, ct);
        var deltaL = length - mLast;

        if (mLast >= length || deltaL <= 0.0)
        {
            return Result.Failure<LayoutCalculationResult>(PlantPositionErrors.RowLengthExhausted);
        }

        var s1 = mLast + (deltaL / k);
        if (s1 <= mLast)
        {
            return Result.Failure<LayoutCalculationResult>(PlantPositionErrors.RowLengthExhausted);
        }

        var pt1 = indexedLine.ExtractPoint(s1);
        if (pt1.X == last.Coordinates.X && pt1.Y == last.Coordinates.Y)
        {
            return Result.Failure<LayoutCalculationResult>(PlantPositionErrors.RowLengthExhausted);
        }

        var candidates = new List<CalculatedCandidatePosition>(sortedExisting.Count + k);

        double minX = double.MaxValue, minY = double.MaxValue;
        double maxX = double.MinValue, maxY = double.MinValue;

        // Existing positions are preserved with action "Unchanged"
        foreach (var p in sortedExisting)
        {
            ct.ThrowIfCancellationRequested();

            var mCoord = ProjectWithMaxMeasure(rowLine, p.Coordinates.Coordinate, ct);
            candidates.Add(new CalculatedCandidatePosition(
                p.PositionCode,
                p.Coordinates,
                mCoord,
                "Unchanged",
                p.Id));

            if (p.Coordinates.X < minX)
            {
                minX = p.Coordinates.X;
            }
            if (p.Coordinates.X > maxX)
            {
                maxX = p.Coordinates.X;
            }
            if (p.Coordinates.Y < minY)
            {
                minY = p.Coordinates.Y;
            }
            if (p.Coordinates.Y > maxY)
            {
                maxY = p.Coordinates.Y;
            }
        }

        // New positions appended
        for (var j = 1; j <= k; j++)
        {
            ct.ThrowIfCancellationRequested();

            var s = mLast + (j * (deltaL / k));
            var coord = indexedLine.ExtractPoint(s);
            var point = Factory.CreatePoint(coord);

            if (!zonePolygon.Covers(point))
            {
                return Result.Failure<LayoutCalculationResult>(PlantPositionErrors.NotWithinZonePolygon);
            }

            int positionCode;
            try
            {
                positionCode = checked(maxExistingCode + j);
            }
            catch (OverflowException)
            {
                return Result.Failure<LayoutCalculationResult>(
                    Error.Validation(PlantPositionValidationCodes.PositionCodeOverflow, "Position code integer overflow."));
            }

            candidates.Add(new CalculatedCandidatePosition(
                positionCode,
                point,
                s,
                "Create",
                null));

            if (coord.X < minX)
            {
                minX = coord.X;
            }
            if (coord.X > maxX)
            {
                maxX = coord.X;
            }
            if (coord.Y < minY)
            {
                minY = coord.Y;
            }
            if (coord.Y > maxY)
            {
                maxY = coord.Y;
            }
        }

        var boundingBox = new PlantPositionBoundingBoxDto(minX, minY, maxX, maxY);
        return Result.Success(new LayoutCalculationResult(candidates, [], boundingBox));
    }
}
