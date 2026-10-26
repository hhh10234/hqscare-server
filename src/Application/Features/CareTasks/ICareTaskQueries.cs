namespace HQSCare.Application.Features.CareTasks;

public interface ICareTaskQueries
{
    Task<IReadOnlyList<OpenTaskDto>> GetOpenTasksForPlantAsync(Guid plantId, CancellationToken ct = default);
}
