namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record FarPlantPositionDto(
    Guid PositionId,
    int PositionCode,
    GeoJsonPointDto Coordinates,
    double DistanceMeters
);
