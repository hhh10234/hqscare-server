namespace HQSCare.Application.Features.Plants.DTOs;

public sealed record PlantPositionSummaryDto(
    Guid Id,
    Guid PlantingRowId,
    string PositionCode
);
