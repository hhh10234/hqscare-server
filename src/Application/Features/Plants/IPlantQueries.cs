using HQSCare.Application.Features.Plants.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.Plants;

public interface IPlantQueries
{
    Task<IReadOnlyList<PlantOpenTaskDto>> GetOpenTasksTargetingPlantAsync(Guid plantId, CancellationToken ct = default);
    Task<MasterDataStatus?> GetVarietyStatusAsync(Guid varietyId, CancellationToken ct = default);
}
