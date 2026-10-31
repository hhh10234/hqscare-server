using HQSCare.Application.Features.Orchards.DTOs;
using NetTopologySuite.Geometries;

namespace HQSCare.Application.Features.Orchards.Common;

public static class GeoJsonPolygonParser
{
    public const int SridWgs84 = 4326;
    private static readonly GeometryFactory Factory = new(new PrecisionModel(), SridWgs84);

    public static bool TryParse(GeoJsonPolygonDto? dto, out Polygon polygon)
    {
        if (TryParsePolygon(dto, out var poly, out _) && poly != null)
        {
            polygon = poly;
            return true;
        }

        polygon = null!;
        return false;
    }

    public static bool TryParsePolygon(GeoJsonPolygonDto? dto, out Polygon? polygon, out string? error)
    {
        polygon = null;
        error = null;

        if (dto == null)
        {
            error = "GeoJSON cannot be null.";
            return false;
        }

        if (!string.Equals(dto.Type, "Polygon", StringComparison.Ordinal))
        {
            error = "GeoJSON type must be Polygon.";
            return false;
        }

        if (dto.Coordinates == null || dto.Coordinates.Length == 0)
        {
            error = "Coordinates cannot be empty.";
            return false;
        }

        foreach (var ring in dto.Coordinates)
        {
            if (ring == null || ring.Length < 4)
            {
                error = "LinearRing must contain at least 4 positions.";
                return false;
            }

            var first = ring[0];
            var last = ring[^1];

            if (first == null || last == null || first.Length != 2 || last.Length != 2)
            {
                error = "Coordinate position must be [longitude, latitude].";
                return false;
            }

            if (Math.Abs(first[0] - last[0]) > double.Epsilon || Math.Abs(first[1] - last[1]) > double.Epsilon)
            {
                error = "LinearRing is not closed: first and last positions must match.";
                return false;
            }

            var distinctPoints = new HashSet<(double X, double Y)>();

            foreach (var pos in ring)
            {
                if (pos == null || pos.Length != 2)
                {
                    error = "Position array must have length 2.";
                    return false;
                }

                var lon = pos[0];
                var lat = pos[1];

                if (double.IsNaN(lon) || double.IsInfinity(lon) || lon is < -180.0 or > 180.0)
                {
                    error = "Longitude out of range [-180, 180].";
                    return false;
                }

                if (double.IsNaN(lat) || double.IsInfinity(lat) || lat is < -90.0 or > 90.0)
                {
                    error = "Latitude out of range [-90, 90].";
                    return false;
                }

                distinctPoints.Add((lon, lat));
            }

            if (distinctPoints.Count < 3)
            {
                error = "LinearRing must contain at least 3 distinct positions.";
                return false;
            }
        }

        try
        {
            var shellCoords = ExtractCoordinates(dto.Coordinates[0]);
            var shell = Factory.CreateLinearRing(shellCoords);

            LinearRing[]? holes = null;
            if (dto.Coordinates.Length > 1)
            {
                holes = new LinearRing[dto.Coordinates.Length - 1];
                for (var i = 1; i < dto.Coordinates.Length; i++)
                {
                    var holeCoords = ExtractCoordinates(dto.Coordinates[i]);
                    holes[i - 1] = Factory.CreateLinearRing(holeCoords);
                }
            }

            var poly = Factory.CreatePolygon(shell, holes);
            if (!poly.IsValid || poly.IsEmpty || poly.SRID != SridWgs84)
            {
                error = "Polygon geometry is invalid.";
                return false;
            }

            polygon = poly;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static GeoJsonPolygonDto? ToGeoJson(Polygon? polygon) => FromPolygon(polygon);

    public static bool IsValidGeoJson(GeoJsonPolygonDto? dto)
    {
        return TryParsePolygon(dto, out var polygon, out _) && polygon != null && polygon.IsValid && !polygon.IsEmpty;
    }

    public static GeoJsonPolygonDto? FromPolygon(Polygon? polygon)
    {
        if (polygon == null || polygon.IsEmpty)
        {
            return null;
        }

        var ringsCount = 1 + polygon.NumInteriorRings;
        var coordinates = new double[ringsCount][][];

        coordinates[0] = ToCoordinatesArray(polygon.ExteriorRing.Coordinates);

        for (var i = 0; i < polygon.NumInteriorRings; i++)
        {
            coordinates[i + 1] = ToCoordinatesArray(polygon.GetInteriorRingN(i).Coordinates);
        }

        return new GeoJsonPolygonDto
        {
            Type = "Polygon",
            Coordinates = coordinates
        };
    }

    private static Coordinate[] ExtractCoordinates(double[][] ring)
    {
        var coords = new Coordinate[ring.Length];
        for (var i = 0; i < ring.Length; i++)
        {
            coords[i] = new Coordinate(ring[i][0], ring[i][1]);
        }

        return coords;
    }

    private static double[][] ToCoordinatesArray(Coordinate[] coords)
    {
        var ring = new double[coords.Length][];
        for (var i = 0; i < coords.Length; i++)
        {
            ring[i] = [coords[i].X, coords[i].Y];
        }

        return ring;
    }
}
