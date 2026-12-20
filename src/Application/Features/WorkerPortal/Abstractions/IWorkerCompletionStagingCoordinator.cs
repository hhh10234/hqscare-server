using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.WorkerPortal;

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
