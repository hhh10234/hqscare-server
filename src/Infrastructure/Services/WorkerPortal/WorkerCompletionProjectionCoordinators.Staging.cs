using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed partial class WorkerCompletionProjectionCoordinators
{
    private sealed record StageViolationEnvelope(bool AbortedPersisted, Error FailureError);

    public async Task<Result> AppendStagedBatchAsync(
        Guid datasetId,
        IReadOnlyList<CareTaskCompletionProjectionRecord> records,
        IReadOnlyList<CareTaskCompletionProjectionPhoto> photos,
        IReadOnlyList<CareTaskCompletionProjectionTextChunk> textChunks,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(photos);
        ArgumentNullException.ThrowIfNull(textChunks);

        context.ChangeTracker.Clear();

        var coordResult = await lockCoordinator.ExecuteAsync(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskCompletionDataset, datasetId)],
            async innerCt =>
            {
                var dataset = await context.CareTaskCompletionDatasets
                    .SingleOrDefaultAsync(d => d.Id == datasetId, innerCt);
                if (dataset is null)
                {
                    return Result.Failure<StageViolationEnvelope>(WorkerPortalErrors.ProjectionUnavailable);
                }

                var canStage = dataset.CanStageBatchWrite();
                if (canStage.IsFailure)
                {
                    if (dataset.State == CompletionDatasetState.Validated)
                    {
                        dataset.Abort(timeProvider.GetUtcNow());
                        await context.SaveChangesAsync(innerCt);
                        return Result.Success(new StageViolationEnvelope(true, WorkerPortalErrors.ProjectionUnavailable));
                    }

                    return Result.Failure<StageViolationEnvelope>(canStage.Error);
                }

                if (records.Count > 0)
                {
                    await context.CareTaskCompletionProjectionRecords.AddRangeAsync(records, innerCt);
                }

                if (photos.Count > 0)
                {
                    await context.CareTaskCompletionProjectionPhotos.AddRangeAsync(photos, innerCt);
                }

                if (textChunks.Count > 0)
                {
                    await context.CareTaskCompletionProjectionTextChunks.AddRangeAsync(textChunks, innerCt);
                }

                await context.SaveChangesAsync(innerCt);
                return Result.Success(new StageViolationEnvelope(false, WorkerPortalErrors.ProjectionUnavailable));
            },
            ct);

        context.ChangeTracker.Clear();

        if (coordResult.IsFailure)
        {
            return Result.Failure(coordResult.Error);
        }

        return coordResult.Value.AbortedPersisted
            ? Result.Failure(coordResult.Value.FailureError)
            : Result.Success();
    }

    public async Task<Result> SealCandidateAsync(Guid datasetId, CancellationToken ct = default)
    {
        context.ChangeTracker.Clear();

        var coordResult = await lockCoordinator.ExecuteAsync<bool>(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskCompletionDataset, datasetId)],
            async innerCt =>
            {
                var dataset = await context.CareTaskCompletionDatasets
                    .SingleOrDefaultAsync(d => d.Id == datasetId, innerCt);
                if (dataset is null)
                {
                    return Result.Failure<bool>(WorkerPortalErrors.ProjectionUnavailable);
                }

                var sealResult = dataset.Seal(timeProvider.GetUtcNow());
                if (sealResult.IsFailure)
                {
                    return Result.Failure<bool>(sealResult.Error);
                }

                await context.SaveChangesAsync(innerCt);
                return Result.Success(true);
            },
            ct);

        context.ChangeTracker.Clear();
        return coordResult.IsFailure ? Result.Failure(coordResult.Error) : Result.Success();
    }

    public async Task<Result> ValidateCandidateAsync(
        Guid datasetId,
        string manifestDigest,
        string serializerVersion,
        long historyCount,
        bool hasCurrent,
        CancellationToken ct = default)
    {
        context.ChangeTracker.Clear();

        var coordResult = await lockCoordinator.ExecuteAsync<bool>(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskCompletionDataset, datasetId)],
            async innerCt =>
            {
                var dataset = await context.CareTaskCompletionDatasets
                    .SingleOrDefaultAsync(d => d.Id == datasetId, innerCt);
                if (dataset is null)
                {
                    return Result.Failure<bool>(WorkerPortalErrors.ProjectionUnavailable);
                }

                var valResult = dataset.ValidateAndMarkValidated(
                    manifestDigest,
                    serializerVersion,
                    historyCount,
                    hasCurrent,
                    timeProvider.GetUtcNow());
                if (valResult.IsFailure)
                {
                    return Result.Failure<bool>(valResult.Error);
                }

                await context.SaveChangesAsync(innerCt);
                return Result.Success(true);
            },
            ct);

        context.ChangeTracker.Clear();
        return coordResult.IsFailure ? Result.Failure(coordResult.Error) : Result.Success();
    }
}
