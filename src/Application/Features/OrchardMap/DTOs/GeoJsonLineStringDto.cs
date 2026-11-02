namespace HQSCare.Application.Features.OrchardMap.DTOs;

public sealed record GeoJsonLineStringDto(string Type, IReadOnlyList<IReadOnlyList<double>> Coordinates);

