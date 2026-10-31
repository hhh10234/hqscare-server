namespace HQSCare.Application.Features.Plants.DTOs;

public sealed record PlantOpenTasksSnapshotDto(
    int OpenTaskCount,
    string? Version,
    IReadOnlyList<PlantOpenTaskDto> Tasks);

