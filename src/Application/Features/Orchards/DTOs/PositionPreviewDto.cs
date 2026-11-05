namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record PositionPreviewDto(
    int PositionCode,
    PositionCoordinatesDto Coordinates,
    double MeasureAlongRow,
    string ExpectedAction,
    Guid? ExistingPositionId);
