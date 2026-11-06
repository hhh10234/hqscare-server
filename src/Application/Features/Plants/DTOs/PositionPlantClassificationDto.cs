namespace HQSCare.Application.Features.Plants.DTOs;

public sealed record PositionPlantClassificationDto(
    Guid PositionId,
    string PositionCode,
    bool IsOccupied,
    Guid? ActivePlantId,
    byte[]? ActivePlantRowVersion,
    bool HasAnyHistory
);
