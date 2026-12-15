using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Domain.Common;

namespace HQSCare.Application.Features.WorkerPortal;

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
