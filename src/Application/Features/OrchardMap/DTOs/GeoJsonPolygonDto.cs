namespace HQSCare.Application.Features.OrchardMap.DTOs;

public sealed record GeoJsonPolygonDto(string Type, IReadOnlyList<IReadOnlyList<IReadOnlyList<double>>> Coordinates);

