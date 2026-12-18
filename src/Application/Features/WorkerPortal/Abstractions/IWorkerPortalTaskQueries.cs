using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal;

public interface IWorkerPortalTaskQueries
{
    Task<Result<WorkerTaskDetailResponse>> GetTaskDetailAsync(
        WorkerTaskActorContext actor,
        CancellationToken ct = default);

    Task<Result<PaginatedList<WorkerProgressUpdateItemResponse>>> GetProgressUpdatesAsync(
        WorkerTaskActorContext actor,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);

    Task<Result<PaginatedList<WorkerResourceItemResponse>>> GetResourcesAsync(
        WorkerTaskActorContext actor,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);

    Task<Result<PaginatedList<WorkerTargetPlantItemResponse>>> GetTargetPlantsAsync(
        WorkerTaskActorContext actor,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);
}
