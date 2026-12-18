using HQSCare.Application.Common.Models;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal;

public interface IWorkerCompletionProjectionQueries
{
    Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemResponse>>>> GetCompletionHistoryAsync(
        WorkerTaskActorContext actor,
        long pageNumber,
        int pageSize,
        string? historyRowVersion,
        CancellationToken ct = default);

    Task<Result<WorkerCompletionReadResult<WorkerCurrentCompletionResponse?>>> GetCurrentCompletionAsync(
        WorkerTaskActorContext actor,
        CancellationToken ct = default);

    Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>>> GetCurrentCompletionPhotosAsync(
        WorkerTaskActorContext actor,
        long pageNumber,
        int pageSize,
        string historyRowVersion,
        CancellationToken ct = default);

    Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>>> GetCurrentCompletionTextChunksAsync(
        WorkerTaskActorContext actor,
        string field,
        long pageNumber,
        int pageSize,
        string historyRowVersion,
        CancellationToken ct = default);

    Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemResponse>>>> GetHistoryCompletionPhotosAsync(
        WorkerTaskActorContext actor,
        long historyOrdinal,
        long pageNumber,
        int pageSize,
        string historyRowVersion,
        CancellationToken ct = default);

    Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkResponse>>>> GetHistoryCompletionTextChunksAsync(
        WorkerTaskActorContext actor,
        long historyOrdinal,
        string field,
        long pageNumber,
        int pageSize,
        string historyRowVersion,
        CancellationToken ct = default);
}
