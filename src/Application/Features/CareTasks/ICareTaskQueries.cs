using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks;

public interface ICareTaskQueries
{
    Task<PaginatedList<CareTaskSummaryDto>> GetPagedAsync(
        Guid memberOrchardId,
        int pageNumber,
        int pageSize,
        CareTaskStatus? status,
        CareTaskType? taskType,
        Guid? zoneId,
        Guid? cropSeasonId,
        DateOnly? fromDate,
        DateOnly? toDate,
        bool isOverdueOnly,
        DateOnly todayInVietnam,
        CancellationToken ct = default);

    Task<CareTaskDetailDto?> GetByIdAsync(
        Guid id,
        Guid ownerId,
        DateOnly todayInVietnam,
        CancellationToken ct = default);

    /// <summary>Returns the labor-cost view of a care task, or null when the task does not exist in the given orchard.</summary>
    Task<TaskLaborCostDto?> GetLaborCostAsync(Guid orchardId, Guid taskId, CancellationToken ct = default);
}
