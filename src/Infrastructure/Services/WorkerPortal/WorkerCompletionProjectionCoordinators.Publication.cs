using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed partial class WorkerCompletionProjectionCoordinators
{
    private sealed record PublishOutcomeEnvelope(bool Committed, Error? FailureError);

    public async Task<Result> PublishValidatedCandidateAsync(
        Guid taskId,
        Guid datasetId,
        byte[] expectedTaskRowVersion,
        long expectedCompletionRevision,
        string expectedManifestDigest,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(expectedTaskRowVersion);

        context.ChangeTracker.Clear();

        var coordResult = await lockCoordinator.ExecuteAsync(
            [
                new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, taskId),
                new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskCompletionDataset, datasetId)
            ],
            async innerCt =>
            {
                var task = await context.CareTasks
                    .AsNoTracking()
                    .Where(t => t.Id == taskId)
                    .Select(t => new { t.RowVersion, t.CompletionRevision, t.MemberOrchardId })
                    .SingleOrDefaultAsync(innerCt);
                var dataset = await context.CareTaskCompletionDatasets
                    .SingleOrDefaultAsync(d => d.Id == datasetId, innerCt);
                var head = await context.CareTaskCompletionProjectionHeads
                    .SingleOrDefaultAsync(h => h.CareTaskId == taskId, innerCt);

                if (task is null || dataset is null)
                {
                    return Result.Failure<PublishOutcomeEnvelope>(WorkerPortalErrors.ProjectionUnavailable);
                }

                var canPublish = dataset.CanPublish(taskId, expectedManifestDigest);
                if (canPublish.IsFailure)
                {
                    return Result.Failure<PublishOutcomeEnvelope>(canPublish.Error);
                }

                var now = timeProvider.GetUtcNow();
                if (!task.RowVersion.AsSpan().SequenceEqual(expectedTaskRowVersion)
                    || task.CompletionRevision != expectedCompletionRevision)
                {
                    var abortResult = dataset.Abort(now);
                    if (abortResult.IsFailure)
                    {
                        return Result.Failure<PublishOutcomeEnvelope>(abortResult.Error);
                    }

                    await context.SaveChangesAsync(innerCt);
                    return Result.Success(new PublishOutcomeEnvelope(false, CommonErrors.ConcurrencyConflict));
                }

                var ownerId = await context.MemberOrchards.AsNoTracking()
                    .Where(orchard => orchard.Id == task.MemberOrchardId)
                    .Select(orchard => orchard.OwnerId)
                    .SingleOrDefaultAsync(innerCt);
                if (!await WorkerCompletionPhotoEvidence.HasCompleteProjectionPhotosAsync(
                    context, taskId, datasetId, task.CompletionRevision, CompletionDatasetState.Validated, ownerId, innerCt))
                {
                    var aborted = dataset.Abort(now);
                    if (aborted.IsFailure)
                    {
                        return Result.Failure<PublishOutcomeEnvelope>(aborted.Error);
                    }

                    await context.SaveChangesAsync(innerCt);
                    return Result.Success(new PublishOutcomeEnvelope(false, WorkerPortalErrors.ProjectionUnavailable));
                }

                var publishDataset = dataset.Publish(taskId, expectedManifestDigest, now);
                if (publishDataset.IsFailure)
                {
                    return Result.Failure<PublishOutcomeEnvelope>(publishDataset.Error);
                }

                if (head is null)
                {
                    head = CareTaskCompletionProjectionHead.CreateNotReady(taskId, now);
                    await context.CareTaskCompletionProjectionHeads.AddAsync(head, innerCt);
                }

                var publishHead = head.PublishDataset(
                    dataset.Id,
                    task.CompletionRevision,
                    dataset.HistoryCount,
                    dataset.HasCurrent,
                    now);
                if (publishHead.IsFailure)
                {
                    return Result.Failure<PublishOutcomeEnvelope>(publishHead.Error);
                }

                await context.SaveChangesAsync(innerCt);
                return Result.Success(new PublishOutcomeEnvelope(true, null));
            },
            ct);

        context.ChangeTracker.Clear();

        if (coordResult.IsFailure)
        {
            return Result.Failure(coordResult.Error);
        }

        return coordResult.Value.Committed
            ? Result.Success()
            : Result.Failure(coordResult.Value.FailureError!);
    }

    public async Task<Result<PublicationResolutionOutcome>> ResolvePublicationCommitUnknownAsync(
        Guid taskId,
        Guid datasetId,
        CancellationToken ct = default)
    {
        context.ChangeTracker.Clear();

        var coordResult = await lockCoordinator.ExecuteAsync(
            [
                new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, taskId),
                new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskCompletionDataset, datasetId)
            ],
            async innerCt =>
            {
                var dataset = await context.CareTaskCompletionDatasets
                    .AsNoTracking()
                    .SingleOrDefaultAsync(d => d.Id == datasetId, innerCt);
                var head = await context.CareTaskCompletionProjectionHeads
                    .AsNoTracking()
                    .SingleOrDefaultAsync(h => h.CareTaskId == taskId, innerCt);

                var committed = dataset is not null
                    && dataset.CareTaskId == taskId
                    && dataset.State == CompletionDatasetState.Published
                    && head is not null
                    && head.Status == ProjectionHeadStatus.Ready
                    && head.ActiveDatasetId == datasetId;

                return Result.Success(committed
                    ? PublicationResolutionOutcome.Committed
                    : PublicationResolutionOutcome.Unproven);
            },
            ct);

        context.ChangeTracker.Clear();
        return coordResult;
    }
}
