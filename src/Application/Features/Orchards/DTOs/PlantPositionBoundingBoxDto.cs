namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record PlantPositionBoundingBoxDto(
    double MinLongitude,
    double MinLatitude,
    double MaxLongitude,
    double MaxLatitude);
