namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record GeoJsonPointDto
{
    public string Type { get; init; } = string.Empty;
    public double[] Coordinates { get; init; } = [];

    public GeoJsonPointDto()
    {
    }

    public GeoJsonPointDto(string type, double[] coordinates)
    {
        Type = type;
        Coordinates = coordinates;
    }
}
