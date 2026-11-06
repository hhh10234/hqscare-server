namespace HQSCare.Application.Features.Plants.DTOs;

public sealed record RowCandidatePositionsProjectionDto(
    Guid PositionId,
    string PositionCode,
    bool HasAnyHistory
);
