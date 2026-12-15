using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed partial class WorkerCompletionProjectionCoordinators
{
    public async Task<Result> DetachSupersededDatasetAsync(
        Guid taskId,
        Guid datasetId,
        CancellationToken ct = default)
    {
        context.ChangeTracker.Clear();

        var coordResult = await lockCoordinator.ExecuteAsync<bool>(
            [
                new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, taskId),
                new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskCompletionDataset, datasetId)
            ],
            async innerCt =>
            {
                var head = await context.CareTaskCompletionProjectionHeads
                    .AsNoTracking()
                    .SingleOrDefaultAsync(h => h.CareTaskId == taskId, innerCt);
                var dataset = await context.CareTaskCompletionDatasets
                    .SingleOrDefaultAsync(d => d.Id == datasetId, innerCt);

                if (dataset is null)
                {
                    return Result.Failure<bool>(WorkerPortalErrors.ProjectionUnavailable);
                }

                var detach = CareTaskCompletionCleanupPolicy.TryBeginDetach(head, dataset, timeProvider.GetUtcNow());
                if (detach.IsFailure)
                {
                    return Result.Failure<bool>(detach.Error);
                }

                await context.SaveChangesAsync(innerCt);
                return Result.Success(true);
            },
            ct);

        context.ChangeTracker.Clear();
        return coordResult.IsFailure ? Result.Failure(coordResult.Error) : Result.Success();
    }

    public async Task<Result<int>> PurgeRetiredDatasetBatchAsync(
        Guid datasetId,
        int batchSize,
        CancellationToken ct = default)
    {
        if (batchSize <= 0)
        {
            return Result.Failure<int>(WorkerPortalErrors.ProjectionUnavailable);
        }

        context.ChangeTracker.Clear();

        var coordResult = await lockCoordinator.ExecuteAsync(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskCompletionDataset, datasetId)],
            async innerCt =>
            {
                var dataset = await context.CareTaskCompletionDatasets
                    .AsNoTracking()
                    .SingleOrDefaultAsync(d => d.Id == datasetId, innerCt);
                if (dataset is null)
                {
                    return Result.Success(0);
                }

                if (dataset.State != CompletionDatasetState.RetiredDeleting)
                {
                    return Result.Failure<int>(WorkerPortalErrors.ProjectionUnavailable);
                }

                var remaining = batchSize;
                var deleted = 0;

                if (remaining > 0)
                {
                    var chunkDeleted = await context.CareTaskCompletionProjectionTextChunks
                        .Where(c => c.DatasetId == datasetId)
                        .OrderBy(c => c.RecordOrdinal)
                        .ThenBy(c => c.TextField)
                        .ThenBy(c => c.ChunkOrdinal)
                        .Take(remaining)
                        .ExecuteDeleteAsync(innerCt);
                    deleted += chunkDeleted;
                    remaining -= chunkDeleted;
                }

                if (remaining > 0)
                {
                    var photoDeleted = await context.CareTaskCompletionProjectionPhotos
                        .Where(p => p.DatasetId == datasetId)
                        .OrderBy(p => p.RecordOrdinal)
                        .ThenBy(p => p.PhotoOrdinal)
                        .Take(remaining)
                        .ExecuteDeleteAsync(innerCt);
                    deleted += photoDeleted;
                    remaining -= photoDeleted;
                }

                if (remaining > 0)
                {
                    var recordDeleted = await context.CareTaskCompletionProjectionRecords
                        .Where(r => r.DatasetId == datasetId)
                        .OrderBy(r => r.RecordOrdinal)
                        .Take(remaining)
                        .ExecuteDeleteAsync(innerCt);
                    deleted += recordDeleted;
                    remaining -= recordDeleted;
                }

                if (remaining > 0)
                {
                    var hasChildren =
                        await context.CareTaskCompletionProjectionTextChunks.AnyAsync(c => c.DatasetId == datasetId, innerCt)
                        || await context.CareTaskCompletionProjectionPhotos.AnyAsync(p => p.DatasetId == datasetId, innerCt)
                        || await context.CareTaskCompletionProjectionRecords.AnyAsync(r => r.DatasetId == datasetId, innerCt);

                    if (!hasChildren)
                    {
                        deleted += await context.CareTaskCompletionDatasets
                            .Where(d => d.Id == datasetId && d.State == CompletionDatasetState.RetiredDeleting)
                            .ExecuteDeleteAsync(innerCt);
                    }
                }

                return Result.Success(deleted);
            },
            ct);

        context.ChangeTracker.Clear();
        return coordResult;
    }

    public async Task<Result<CleanupResolutionOutcome>> ResolveAndResumeUnknownCommitAsync(
        Guid taskId,
        Guid datasetId,
        int batchSize,
        CancellationToken ct = default)
    {
        if (batchSize <= 0)
        {
            return Result.Failure<CleanupResolutionOutcome>(WorkerPortalErrors.ProjectionUnavailable);
        }

        context.ChangeTracker.Clear();

        var checkResult = await lockCoordinator.ExecuteAsync(
            [
                new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, taskId),
                new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskCompletionDataset, datasetId)
            ],
            async innerCt =>
            {
                var dataset = await context.CareTaskCompletionDatasets
                    .AsNoTracking()
                    .SingleOrDefaultAsync(d => d.Id == datasetId && d.CareTaskId == taskId, innerCt);

                if (dataset is null)
                {
                    return Result.Success(CleanupResolutionOutcome.PurgedComplete);
                }

                if (dataset.State != CompletionDatasetState.RetiredDeleting)
                {
                    return Result.Success(CleanupResolutionOutcome.Unproven);
                }

                return Result.Success(CleanupResolutionOutcome.RetiredPendingPurge);
            },
            ct);

        context.ChangeTracker.Clear();

        if (checkResult.IsFailure)
        {
            return Result.Failure<CleanupResolutionOutcome>(checkResult.Error);
        }

        if (checkResult.Value != CleanupResolutionOutcome.RetiredPendingPurge)
        {
            return checkResult;
        }

        var purgeResult = await PurgeRetiredDatasetBatchAsync(datasetId, batchSize, ct);
        if (purgeResult.IsFailure)
        {
            return Result.Failure<CleanupResolutionOutcome>(purgeResult.Error);
        }

        var stillExists = await lockCoordinator.ExecuteAsync(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskCompletionDataset, datasetId)],
            async innerCt => Result.Success(
                await context.CareTaskCompletionDatasets.AsNoTracking().AnyAsync(d => d.Id == datasetId, innerCt)),
            ct);

        if (stillExists.IsFailure)
        {
            return Result.Failure<CleanupResolutionOutcome>(stillExists.Error);
        }

        return Result.Success(stillExists.Value
            ? CleanupResolutionOutcome.RetiredPendingPurge
            : CleanupResolutionOutcome.PurgedComplete);
    }
}
