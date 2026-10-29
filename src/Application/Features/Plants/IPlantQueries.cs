using HQSCare.Application.Features.Plants.DTOs;

namespace HQSCare.Application.Features.Plants;

public interface IPlantQueries
{
    Task<IReadOnlyList<PlantOpenTaskDto>> GetOpenTasksTargetingPlantAsync(Guid plantId, CancellationToken ct = default);
}

