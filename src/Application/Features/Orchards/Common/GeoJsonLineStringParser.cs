using HQSCare.Application.Features.Orchards.DTOs;
using NetTopologySuite.Geometries;

namespace HQSCare.Application.Features.Orchards.Common;

public static class GeoJsonLineStringParser
{
    public const int SridWgs84 = 4326;
    private static readonly GeometryFactory Factory = new(new PrecisionModel(), SridWgs84);

    public static bool TryParse(GeoJsonLineStringDto? dto, out LineString lineString)
    {
        if (TryParseLineString(dto, out var line, out _) && line != null)
        {
            lineString = line;
            return true;
        }

        lineString = null!;
        return false;
    }

    public static bool TryParseLineString(GeoJsonLineStringDto? dto, out LineString? lineString, out string? error)
    {
        lineString = null;
        error = null;

        if (dto == null)
        {
            error = "GeoJSON cannot be null.";
            return false;
        }

        if (!string.Equals(dto.Type, "LineString", StringComparison.Ordinal))
        {
            error = "GeoJSON type must be LineString.";
            return false;
        }

        if (dto.Coordinates == null || dto.Coordinates.Length < 2)
        {
            error = "LineString must contain at least 2 positions.";
            return false;
        }

        var coords = new Coordinate[dto.Coordinates.Length];

        for (var i = 0; i < dto.Coordinates.Length; i++)
        {
            var pos = dto.Coordinates[i];
            if (pos == null || pos.Length != 2)
            {
                error = "Coordinate position must be [longitude, latitude].";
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

            coords[i] = new Coordinate(lon, lat);
        }

        try
        {
            var line = Factory.CreateLineString(coords);
            if (!line.IsValid || line.IsEmpty || line.SRID != SridWgs84 || line.NumPoints < 2)
            {
                error = "LineString geometry is invalid.";
                return false;
            }

            lineString = line;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    public static GeoJsonLineStringDto? ToGeoJson(LineString? lineString) => FromLineString(lineString);

    public static bool IsValidGeoJson(GeoJsonLineStringDto? dto)
    {
        return TryParseLineString(dto, out var line, out _) && line != null && line.IsValid && !line.IsEmpty;
    }

    public static GeoJsonLineStringDto? FromLineString(LineString? lineString)
    {
        if (lineString == null || lineString.IsEmpty)
        {
            return null;
        }

        var coordinates = new double[lineString.NumPoints][];
        for (var i = 0; i < lineString.NumPoints; i++)
        {
            var coord = lineString.GetCoordinateN(i);
            coordinates[i] = [coord.X, coord.Y];
        }

        return new GeoJsonLineStringDto
        {
            Type = "LineString",
            Coordinates = coordinates
        };
    }
}
