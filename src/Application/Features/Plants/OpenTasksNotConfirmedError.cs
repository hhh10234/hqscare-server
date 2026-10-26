using HQSCare.Application.Features.CareTasks;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.Plants;

// Carries the open tasks so the client can show them (MSG-41) before resending with confirmOpenTasks = true.
// Lives in Application because OpenTaskDto is a read-side DTO the Domain must not know.
public sealed record OpenTasksNotConfirmedError : Error
{
    public OpenTasksNotConfirmedError(IReadOnlyList<OpenTaskDto> openTasks)
        : base(PlantErrors.OpenTasksNotConfirmed.Code, PlantErrors.OpenTasksNotConfirmed.Description, PlantErrors.OpenTasksNotConfirmed.Type)
    {
        OpenTasks = openTasks;
    }

    public IReadOnlyList<OpenTaskDto> OpenTasks { get; init; }
}
