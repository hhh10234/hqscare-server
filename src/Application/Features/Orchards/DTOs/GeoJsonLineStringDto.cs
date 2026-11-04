namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record GeoJsonLineStringDto
{
    public string Type { get; init; } = string.Empty;
    public double[][] Coordinates { get; init; } = [];

    public GeoJsonLineStringDto()
    {
    }

    public GeoJsonLineStringDto(string type, double[][] coordinates)
    {
        Type = type;
        Coordinates = coordinates;
    }
}
