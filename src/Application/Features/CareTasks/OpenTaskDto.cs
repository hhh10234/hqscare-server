namespace HQSCare.Application.Features.CareTasks;

public sealed record OpenTaskDto(
    Guid Id,
    string TaskType,
    string Status,
    DateOnly ExecutionDate);
