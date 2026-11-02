namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record GeoJsonPolygonDto
{
    public string Type { get; init; } = string.Empty;

    public double[][][] Coordinates { get; init; } = [];

    public GeoJsonPolygonDto()
    {
    }

    public GeoJsonPolygonDto(string type, double[][][] coordinates)
    {
        Type = type;
        Coordinates = coordinates;
    }
}
