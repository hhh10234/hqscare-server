namespace HQSCare.Application.Features.Orchards.DTOs;

public sealed record DeletePlantPositionResponseDto(
    Guid PositionId,
    string DeletionMode,
    int RemainingPositionCount);
