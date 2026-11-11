using HQSCare.Application.Features.CareTasks.DTOs;

namespace HQSCare.Application.Features.CareTasks;

public interface ICareTaskQueries
{
    /// <summary>Returns the labor-cost view of a care task, or null when the task does not exist in the given orchard.</summary>
    Task<TaskLaborCostDto?> GetLaborCostAsync(Guid orchardId, Guid taskId, CancellationToken ct = default);
}
