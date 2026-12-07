using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using NetTopologySuite.Geometries;
using NetTopologySuite.Operation.Distance;

namespace HQSCare.Application.Features.Orchards.Common;

public static class OrchardSpatialTransformHelper
{
    public const int SridWgs84 = 4326;
    public const double MetersPerDegreeLatitude = 111_320.0;
    public const double MicroSnapToleranceDegrees = 1e-9;
    public const double MaxAllowedAbsoluteLatitude = 89.999;

    public static readonly GeometryFactory Wgs84Factory = new(new PrecisionModel(), SridWgs84);
    public static readonly GeometryFactory MetricFactory = new(new PrecisionModel(), 0);

    public readonly record struct AffineTranslationParams(
        double OriginLon,
        double OriginLat,
        double TargetLon,
        double TargetLat,
        double LonScale);

    public static Result<AffineTranslationParams> CreateAffineTranslation(
        double originLon,
        double originLat,
        double targetLon,
        double targetLat)
    {
        if (!double.IsFinite(originLon) || !double.IsFinite(originLat)
            || !double.IsFinite(targetLon) || !double.IsFinite(targetLat)
            || Math.Abs(originLat) >= MaxAllowedAbsoluteLatitude
            || Math.Abs(targetLat) >= MaxAllowedAbsoluteLatitude
            || targetLon is < -180.0 or > 180.0)
        {
            return Result.Failure<AffineTranslationParams>(MemberOrchardErrors.InvalidBoundaryGeometry);
        }

        var originCos = Math.Cos(originLat * Math.PI / 180.0);
        var targetCos = Math.Cos(targetLat * Math.PI / 180.0);
        if (originCos <= 0.0 || targetCos <= 0.0)
        {
            return Result.Failure<AffineTranslationParams>(MemberOrchardErrors.InvalidBoundaryGeometry);
        }

        return Result.Success(new AffineTranslationParams(
            originLon,
            originLat,
            targetLon,
            targetLat,
            originCos / targetCos));
    }

    public static double ComputeMetersPerDegreeLongitude(double referenceLatitudeDegrees)
    {
        var clampedLat = Math.Clamp(referenceLatitudeDegrees, -MaxAllowedAbsoluteLatitude, MaxAllowedAbsoluteLatitude);
        return MetersPerDegreeLatitude * Math.Cos(clampedLat * Math.PI / 180.0);
    }

    public static Coordinate ToMetricCoordinate(
        double lon,
        double lat,
        double originLon,
        double originLat,
        double metersPerDegLon)
    {
        var x = (lon - originLon) * metersPerDegLon;
        var y = (lat - originLat) * MetersPerDegreeLatitude;
        return new Coordinate(x, y);
    }

    public static Coordinate ToWgs84Coordinate(
        double metricX,
        double metricY,
        double originLon,
        double originLat,
        double metersPerDegLon)
    {
        var lon = originLon + (metricX / metersPerDegLon);
        var lat = originLat + (metricY / MetersPerDegreeLatitude);
        return new Coordinate(lon, lat);
    }

    public static Polygon ToMetricPolygon(Polygon wgsPolygon, double originLon, double originLat)
    {
        ArgumentNullException.ThrowIfNull(wgsPolygon);

        var metersPerDegLon = ComputeMetersPerDegreeLongitude(originLat);
        var shell = ConvertRing(wgsPolygon.ExteriorRing, c => ToMetricCoordinate(c.X, c.Y, originLon, originLat, metersPerDegLon), MetricFactory);
        LinearRing[]? holes = null;
        if (wgsPolygon.NumInteriorRings > 0)
        {
            holes = new LinearRing[wgsPolygon.NumInteriorRings];
            for (var i = 0; i < wgsPolygon.NumInteriorRings; i++)
            {
                holes[i] = ConvertRing(wgsPolygon.GetInteriorRingN(i), c => ToMetricCoordinate(c.X, c.Y, originLon, originLat, metersPerDegLon), MetricFactory);
            }
        }

        return MetricFactory.CreatePolygon(shell, holes);
    }

    public static LineString ToMetricLineString(LineString wgsLine, double originLon, double originLat)
    {
        ArgumentNullException.ThrowIfNull(wgsLine);

        var metersPerDegLon = ComputeMetersPerDegreeLongitude(originLat);
        var coords = new Coordinate[wgsLine.NumPoints];
        for (var i = 0; i < wgsLine.NumPoints; i++)
        {
            var c = wgsLine.GetCoordinateN(i);
            coords[i] = ToMetricCoordinate(c.X, c.Y, originLon, originLat, metersPerDegLon);
        }

        return MetricFactory.CreateLineString(coords);
    }

    public static double ComputeApproximateAreaSquareMeters(Polygon wgsPolygon)
    {
        ArgumentNullException.ThrowIfNull(wgsPolygon);
        if (wgsPolygon.IsEmpty)
        {
            return 0.0;
        }

        var centroid = wgsPolygon.Centroid;
        var metric = ToMetricPolygon(wgsPolygon, centroid.X, centroid.Y);
        return metric.Area;
    }

    public static double ComputeApproximateLengthMeters(LineString wgsLine)
    {
        ArgumentNullException.ThrowIfNull(wgsLine);
        if (wgsLine.IsEmpty)
        {
            return 0.0;
        }

        var centroid = wgsLine.Centroid;
        var metric = ToMetricLineString(wgsLine, centroid.X, centroid.Y);
        return metric.Length;
    }

    public static Result<Polygon> TransformPolygonAndSnap(
        Polygon source,
        AffineTranslationParams affine,
        Polygon? containerPolygon,
        Error containmentError)
    {
        ArgumentNullException.ThrowIfNull(source);

        if (!TryTransformRing(source.ExteriorRing, affine, out var shellCoords))
        {
            return Result.Failure<Polygon>(MemberOrchardErrors.InvalidBoundaryGeometry);
        }

        var holeCoordArrays = new Coordinate[source.NumInteriorRings][];
        for (var i = 0; i < source.NumInteriorRings; i++)
        {
            if (!TryTransformRing(source.GetInteriorRingN(i), affine, out var hCoords))
            {
                return Result.Failure<Polygon>(MemberOrchardErrors.InvalidBoundaryGeometry);
            }

            holeCoordArrays[i] = hCoords;
        }

        if (containerPolygon is not null)
        {
            if (!TrySnapRingToContainer(shellCoords, containerPolygon))
            {
                return Result.Failure<Polygon>(containmentError);
            }

            for (var i = 0; i < holeCoordArrays.Length; i++)
            {
                if (!TrySnapRingToContainer(holeCoordArrays[i], containerPolygon))
                {
                    return Result.Failure<Polygon>(containmentError);
                }
            }
        }

        var shell = Wgs84Factory.CreateLinearRing(shellCoords);
        var holes = holeCoordArrays.Length == 0
            ? null
            : holeCoordArrays.Select(Wgs84Factory.CreateLinearRing).ToArray();

        var transformed = Wgs84Factory.CreatePolygon(shell, holes);
        if (!transformed.IsValid || transformed.IsEmpty || transformed.SRID != SridWgs84)
        {
            return Result.Failure<Polygon>(MemberOrchardErrors.InvalidBoundaryGeometry);
        }

        if (containerPolygon is not null && !containerPolygon.Covers(transformed))
        {
            return Result.Failure<Polygon>(containmentError);
        }

        return Result.Success(transformed);
    }

    public static Result<LineString> TransformLineStringAndSnap(
        LineString source,
        AffineTranslationParams affine,
        Polygon containerPolygon,
        Error containmentError)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(containerPolygon);

        var coords = new Coordinate[source.NumPoints];
        for (var i = 0; i < source.NumPoints; i++)
        {
            if (!TryTransformCoordinate(source.GetCoordinateN(i), affine, out var transformedCoord))
            {
                return Result.Failure<LineString>(MemberOrchardErrors.InvalidBoundaryGeometry);
            }

            coords[i] = transformedCoord;
        }

        if (!TrySnapCoordinatesToContainer(coords, containerPolygon))
        {
            return Result.Failure<LineString>(containmentError);
        }

        var transformed = Wgs84Factory.CreateLineString(coords);
        if (!transformed.IsValid || transformed.IsEmpty || transformed.NumPoints < 2 || transformed.SRID != SridWgs84)
        {
            return Result.Failure<LineString>(PlantingRowErrors.InvalidGeometry);
        }

        if (!containerPolygon.Covers(transformed))
        {
            return Result.Failure<LineString>(containmentError);
        }

        return Result.Success(transformed);
    }

    public static Result<Point> TransformPointAndSnap(
        Point source,
        AffineTranslationParams affine,
        Polygon containerPolygon,
        Error containmentError)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(containerPolygon);

        if (!TryTransformCoordinate(source.Coordinate, affine, out var transformedCoord))
        {
            return Result.Failure<Point>(MemberOrchardErrors.InvalidBoundaryGeometry);
        }

        if (!TrySnapSingleCoordinateToContainer(ref transformedCoord, containerPolygon))
        {
            return Result.Failure<Point>(containmentError);
        }

        var point = Wgs84Factory.CreatePoint(transformedCoord);
        if (!point.IsValid || point.IsEmpty || point.SRID != SridWgs84)
        {
            return Result.Failure<Point>(PlantPositionErrors.InvalidCoordinates);
        }

        if (!containerPolygon.Covers(point))
        {
            return Result.Failure<Point>(containmentError);
        }

        return Result.Success(point);
    }

    public static bool TrySnapLineStringToContainer(LineString line, Polygon container, out LineString snapped)
    {
        snapped = line;
        if (container.Covers(line))
        {
            return true;
        }

        var coords = line.Coordinates.Select(c => c.Copy()).ToArray();
        if (!TrySnapCoordinatesToContainer(coords, container))
        {
            return false;
        }

        var candidate = Wgs84Factory.CreateLineString(coords);
        if (!candidate.IsValid || candidate.IsEmpty || !container.Covers(candidate))
        {
            return false;
        }

        snapped = candidate;
        return true;
    }

    public static bool TrySnapPointToContainer(Point point, Polygon container, out Point snapped)
    {
        snapped = point;
        if (container.Covers(point))
        {
            return true;
        }

        var coord = point.Coordinate.Copy();
        if (!TrySnapSingleCoordinateToContainer(ref coord, container))
        {
            return false;
        }

        var candidate = Wgs84Factory.CreatePoint(coord);
        if (!candidate.IsValid || candidate.IsEmpty || !container.Covers(candidate))
        {
            return false;
        }

        snapped = candidate;
        return true;
    }

    private static bool TryTransformCoordinate(
        Coordinate source,
        AffineTranslationParams affine,
        out Coordinate transformed)
    {
        var lon = affine.TargetLon + ((source.X - affine.OriginLon) * affine.LonScale);
        var lat = affine.TargetLat + (source.Y - affine.OriginLat);

        if (!double.IsFinite(lon) || !double.IsFinite(lat)
            || lon is < -180.0 or > 180.0
            || lat is < -90.0 or > 90.0)
        {
            transformed = default!;
            return false;
        }

        transformed = new Coordinate(lon, lat);
        return true;
    }

    private static bool TryTransformRing(
        LineString ring,
        AffineTranslationParams affine,
        out Coordinate[] transformedCoords)
    {
        var count = ring.NumPoints;
        transformedCoords = new Coordinate[count];
        for (var i = 0; i < count - 1; i++)
        {
            if (!TryTransformCoordinate(ring.GetCoordinateN(i), affine, out var c))
            {
                return false;
            }

            transformedCoords[i] = c;
        }

        if (count > 0)
        {
            transformedCoords[count - 1] = transformedCoords[0].Copy();
        }

        return true;
    }

    private static bool TrySnapRingToContainer(Coordinate[] ringCoords, Polygon container)
    {
        for (var i = 0; i < ringCoords.Length - 1; i++)
        {
            if (!TrySnapSingleCoordinateToContainer(ref ringCoords[i], container))
            {
                return false;
            }
        }

        if (ringCoords.Length > 0)
        {
            ringCoords[^1] = ringCoords[0].Copy();
        }

        return true;
    }

    private static bool TrySnapCoordinatesToContainer(Coordinate[] coords, Polygon container)
    {
        for (var i = 0; i < coords.Length; i++)
        {
            if (!TrySnapSingleCoordinateToContainer(ref coords[i], container))
            {
                return false;
            }
        }

        return true;
    }

    private static bool TrySnapSingleCoordinateToContainer(ref Coordinate coord, Polygon container)
    {
        var pt = Wgs84Factory.CreatePoint(coord);
        if (container.Covers(pt))
        {
            return true;
        }

        var distance = DistanceOp.Distance(container, pt);
        if (distance >= MicroSnapToleranceDegrees)
        {
            return false;
        }

        var nearest = DistanceOp.NearestPoints(container, pt)[0].Copy();
        var candidate = Wgs84Factory.CreatePoint(nearest);
        if (container.Covers(candidate))
        {
            coord = nearest;
            return true;
        }

        // Handle rare IEEE-754 boundary rounding where the projected point falls ~1e-15 outside Covers().
        var interior = container.InteriorPoint.Coordinate;
        var dx = interior.X - nearest.X;
        var dy = interior.Y - nearest.Y;
        var len = Math.Sqrt((dx * dx) + (dy * dy));
        if (len > 0.0)
        {
            var nudged = new Coordinate(
                Math.Clamp(nearest.X + ((dx / len) * 1e-11), -180.0, 180.0),
                Math.Clamp(nearest.Y + ((dy / len) * 1e-11), -90.0, 90.0));
            if (container.Covers(Wgs84Factory.CreatePoint(nudged)))
            {
                coord = nudged;
                return true;
            }
        }

        return false;
    }

    private static LinearRing ConvertRing(
        LineString ring,
        Func<Coordinate, Coordinate> converter,
        GeometryFactory factory)
    {
        var coords = new Coordinate[ring.NumPoints];
        for (var i = 0; i < ring.NumPoints - 1; i++)
        {
            coords[i] = converter(ring.GetCoordinateN(i));
        }

        if (ring.NumPoints > 0)
        {
            coords[^1] = coords[0].Copy();
        }

        return factory.CreateLinearRing(coords);
    }
}
