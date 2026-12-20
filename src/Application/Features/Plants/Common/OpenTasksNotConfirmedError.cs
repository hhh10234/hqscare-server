using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Application.Features.Plants.Common;

public sealed record OpenTasksNotConfirmedError : Error
{
    public OpenTasksNotConfirmedError(PlantOpenTasksSnapshotResponse snapshot)
        : base(PlantErrors.OpenTasksNotConfirmed.Code, PlantErrors.OpenTasksNotConfirmed.Description, ErrorType.Conflict)
    {
        OpenTasks = snapshot.Tasks;
        OpenTaskCount = snapshot.OpenTaskCount;
        OpenTasksVersion = snapshot.Version;
    }

    public IReadOnlyList<PlantOpenTaskResponse> OpenTasks { get; init; }

    public int OpenTaskCount { get; init; }

    public string? OpenTasksVersion { get; init; }
}
