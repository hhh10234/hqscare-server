using HQSCare.Application.Features.Plants.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.Plants;

public sealed record OpenTasksNotConfirmedError : Error
{
    public OpenTasksNotConfirmedError(PlantOpenTasksSnapshotDto snapshot)
        : base(PlantErrors.OpenTasksNotConfirmed.Code, PlantErrors.OpenTasksNotConfirmed.Description, ErrorType.Conflict)
    {
        OpenTasks = snapshot.Tasks;
        OpenTaskCount = snapshot.OpenTaskCount;
        OpenTasksVersion = snapshot.Version;
    }

    public IReadOnlyList<PlantOpenTaskDto> OpenTasks { get; init; }

    public int OpenTaskCount { get; init; }

    public string? OpenTasksVersion { get; init; }
}
