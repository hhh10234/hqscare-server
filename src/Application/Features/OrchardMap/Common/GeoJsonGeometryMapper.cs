using HQSCare.Application.Features.OrchardMap.Contracts;
using NetTopologySuite.Geometries;

namespace HQSCare.Application.Features.OrchardMap.Common;

// GeoJSON geometry objects are built by hand so the API needs no extra serialization package (RFC 7946 order: longitude, latitude).
public static class GeoJsonGeometryMapper
{
    private const string _polygonType = "Polygon";
    private const string _lineStringType = "LineString";
    private const string _pointType = "Point";

    public static GeoJsonPolygon ToGeoJson(Polygon polygon)
    {
        var rings = new IReadOnlyList<IReadOnlyList<double>>[1 + polygon.NumInteriorRings];
        rings[0] = ToPositions(polygon.ExteriorRing.Coordinates);
        for (var i = 0; i < polygon.NumInteriorRings; i++)
        {
            rings[i + 1] = ToPositions(polygon.GetInteriorRingN(i).Coordinates);
        }

        return new GeoJsonPolygon(_polygonType, rings);
    }

    public static GeoJsonLineString ToGeoJson(LineString line) =>
        new(_lineStringType, ToPositions(line.Coordinates));

    public static GeoJsonPoint ToGeoJson(Point point) =>
        new(_pointType, [point.X, point.Y]);

    private static IReadOnlyList<double>[] ToPositions(Coordinate[] coordinates)
    {
        var positions = new IReadOnlyList<double>[coordinates.Length];
        for (var i = 0; i < coordinates.Length; i++)
        {
            positions[i] = [coordinates[i].X, coordinates[i].Y];
        }

        return positions;
    }
}
