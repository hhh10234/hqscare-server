namespace HQSCare.Application.Features.OrchardMap.DTOs;

public sealed record GeoJsonPointDto(string Type, IReadOnlyList<double> Coordinates);

