using HQSCare.Application.Features.Plants.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.Plants;

public sealed record OpenTasksNotConfirmedError : Error
{
    public OpenTasksNotConfirmedError(IReadOnlyList<PlantOpenTaskDto> openTasks)
        : base(PlantErrors.OpenTasksNotConfirmed.Code, PlantErrors.OpenTasksNotConfirmed.Description, ErrorType.Conflict)
    {
        OpenTasks = openTasks;
    }

    public IReadOnlyList<PlantOpenTaskDto> OpenTasks { get; init; }
}
