using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.CareTasks;

public interface ICareTaskQueries
{
    Task<PaginatedList<CareTaskSummaryResponse>> GetPagedAsync(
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

    Task<PaginatedList<CareTaskProgressUpdateResponse>?> GetProgressUpdatesAsync(
        Guid id, Guid ownerId, int pageNumber, int pageSize, CancellationToken ct = default);

    Task<CareTaskDetailResponse?> GetByIdAsync(
        Guid id,
        Guid ownerId,
        DateOnly todayInVietnam,
        CancellationToken ct = default);

    /// <summary>Returns the labor-cost view of a care task, or null when the task does not exist in the given orchard.</summary>
    Task<TaskLaborCostResponse?> GetLaborCostAsync(Guid orchardId, Guid taskId, CancellationToken ct = default);

    /// <summary>
    /// Returns one page of executed (Completed or Verified) care tasks of the orchard with their labor-cost state,
    /// newest completion first. Filtering, counting, ordering, paging and projection run in the database.
    /// </summary>
    Task<PaginatedList<ExecutedCareTaskResponse>> GetExecutedPagedAsync(
        Guid orchardId,
        CareTaskStatus? status,
        bool? laborCostRecorded,
        DateOnly? fromDate,
        DateOnly? toDate,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);
}
