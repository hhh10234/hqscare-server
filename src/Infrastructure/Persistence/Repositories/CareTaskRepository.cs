using HQSCare.Application.Features.CareTasks;

namespace HQSCare.Infrastructure.Persistence.Repositories;

// Temporary: the CareTask aggregate does not exist yet, so no plant can have open tasks.
// Replace with a real query when Care/Corrective Tasks are implemented (plan 2026-10-26-uc039-change-plant-status).
internal sealed class CareTaskRepository : ICareTaskQueries
{
    public Task<IReadOnlyList<OpenTaskDto>> GetOpenTasksForPlantAsync(Guid plantId, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<OpenTaskDto>>([]);
    }
}
