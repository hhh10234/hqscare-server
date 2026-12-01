using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.WorkerPortal.Projection;

public sealed record WorkerCompletionReadResult<T>(T Payload, string HistoryRowVersion);

public enum PublicationResolutionOutcome
{
    Unproven = 1,
    Committed = 2
}

public enum CleanupResolutionOutcome
{
    Unproven = 1,
    RetiredPendingPurge = 2,
    PurgedComplete = 3
}

public interface IWorkerPortalTaskQueries
{
    Task<Result<WorkerTaskDetailDto>> GetTaskDetailAsync(
        WorkerTaskActorContext actor,
        CancellationToken ct = default);

    Task<Result<PaginatedList<WorkerProgressUpdateItemDto>>> GetProgressUpdatesAsync(
        WorkerTaskActorContext actor,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);

    Task<Result<PaginatedList<WorkerResourceItemDto>>> GetResourcesAsync(
        WorkerTaskActorContext actor,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);

    Task<Result<PaginatedList<WorkerTargetPlantItemDto>>> GetTargetPlantsAsync(
        WorkerTaskActorContext actor,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default);
}

public interface IWorkerCompletionProjectionQueries
{
    Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionHistoryItemDto>>>> GetCompletionHistoryAsync(
        WorkerTaskActorContext actor,
        long pageNumber,
        int pageSize,
        string? historyRowVersion,
        CancellationToken ct = default);

    Task<Result<WorkerCompletionReadResult<WorkerCurrentCompletionDto?>>> GetCurrentCompletionAsync(
        WorkerTaskActorContext actor,
        CancellationToken ct = default);

    Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemDto>>>> GetCurrentCompletionPhotosAsync(
        WorkerTaskActorContext actor,
        long pageNumber,
        int pageSize,
        string historyRowVersion,
        CancellationToken ct = default);

    Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>>>> GetCurrentCompletionTextChunksAsync(
        WorkerTaskActorContext actor,
        string field,
        long pageNumber,
        int pageSize,
        string historyRowVersion,
        CancellationToken ct = default);

    Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionPhotoItemDto>>>> GetHistoryCompletionPhotosAsync(
        WorkerTaskActorContext actor,
        long historyOrdinal,
        long pageNumber,
        int pageSize,
        string historyRowVersion,
        CancellationToken ct = default);

    Task<Result<WorkerCompletionReadResult<WorkerPortalPaginatedList<WorkerCompletionTextChunkDto>>>> GetHistoryCompletionTextChunksAsync(
        WorkerTaskActorContext actor,
        long historyOrdinal,
        string field,
        long pageNumber,
        int pageSize,
        string historyRowVersion,
        CancellationToken ct = default);
}

public interface IWorkerCompletionPublicationCoordinator
{
    Task<Result> PublishValidatedCandidateAsync(
        Guid taskId,
        Guid datasetId,
        byte[] expectedTaskRowVersion,
        long expectedCompletionRevision,
        string expectedManifestDigest,
        CancellationToken ct = default);

    Task<Result<PublicationResolutionOutcome>> ResolvePublicationCommitUnknownAsync(
        Guid taskId,
        Guid datasetId,
        CancellationToken ct = default);
}

public interface IWorkerCompletionCleanupCoordinator
{
    Task<Result> DetachSupersededDatasetAsync(
        Guid taskId,
        Guid datasetId,
        CancellationToken ct = default);

    Task<Result<int>> PurgeRetiredDatasetBatchAsync(
        Guid datasetId,
        int batchSize,
        CancellationToken ct = default);

    Task<Result<CleanupResolutionOutcome>> ResolveAndResumeUnknownCommitAsync(
        Guid taskId,
        Guid datasetId,
        int batchSize,
        CancellationToken ct = default);
}

public interface IWorkerCompletionStagingCoordinator
{
    Task<Result> AppendStagedBatchAsync(
        Guid datasetId,
        IReadOnlyList<CareTaskCompletionProjectionRecord> records,
        IReadOnlyList<CareTaskCompletionProjectionPhoto> photos,
        IReadOnlyList<CareTaskCompletionProjectionTextChunk> textChunks,
        CancellationToken ct = default);

    Task<Result> SealCandidateAsync(
        Guid datasetId,
        CancellationToken ct = default);

    Task<Result> ValidateCandidateAsync(
        Guid datasetId,
        string manifestDigest,
        string serializerVersion,
        long historyCount,
        bool hasCurrent,
        CancellationToken ct = default);

    Task<Result<Guid>> StageChunkedExportAsync(
        Guid taskId,
        int maxChunksPerRead,
        Func<int, CancellationToken, Task>? betweenChunksHook = null,
        CancellationToken ct = default);
}
