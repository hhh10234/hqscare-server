using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.WorkerPortal.Projection;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Services;

/// <summary>
/// Transactional SQL coordinators for completion projection publication, two-phase cleanup,
/// chunked staging, and CommitUnknown outcome reconciliation.
/// </summary>
internal sealed class WorkerCompletionProjectionCoordinators(
    ApplicationDbContext context,
    WorkerPortalLockCoordinator lockCoordinator,
    TimeProvider timeProvider)
    : IWorkerCompletionPublicationCoordinator,
      IWorkerCompletionCleanupCoordinator,
      IWorkerCompletionStagingCoordinator
{
    private sealed record PublishOutcomeEnvelope(bool Committed, Error? FailureError);

    private sealed record StageViolationEnvelope(bool AbortedPersisted, Error FailureError);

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
                    .SingleOrDefaultAsync(t => t.Id == taskId, innerCt);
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

    public async Task<Result<Guid>> StageChunkedExportAsync(
        Guid taskId,
        int maxChunksPerRead,
        Func<int, CancellationToken, Task>? betweenChunksHook = null,
        CancellationToken ct = default)
    {
        if (maxChunksPerRead <= 0)
        {
            return Result.Failure<Guid>(WorkerPortalErrors.ProjectionUnavailable);
        }

        context.ChangeTracker.Clear();

        var initPin = await lockCoordinator.ExecuteAsync<(byte[] RowVersion, long Revision, TaskCompletionPayload? Payload, Guid OwnerId, Guid DatasetId)>(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, taskId)],
            async innerCt =>
            {
                var task = await context.CareTasks
                    .AsNoTracking()
                    .SingleOrDefaultAsync(t => t.Id == taskId, innerCt);
                if (task is null)
                {
                    return Result.Failure<(byte[] RowVersion, long Revision, TaskCompletionPayload? Payload, Guid OwnerId, Guid DatasetId)>(
                        CareTaskErrors.NotFound(taskId));
                }

                var ownerId = await context.MemberOrchards
                    .AsNoTracking()
                    .Where(o => o.Id == task.MemberOrchardId)
                    .Select(o => o.OwnerId)
                    .SingleOrDefaultAsync(innerCt);

                var dataset = CareTaskCompletionDataset.CreateBuilding(
                    taskId,
                    task.CompletionRevision,
                    timeProvider.GetUtcNow());
                await context.CareTaskCompletionDatasets.AddAsync(dataset, innerCt);
                await context.SaveChangesAsync(innerCt);

                return Result.Success<(byte[] RowVersion, long Revision, TaskCompletionPayload? Payload, Guid OwnerId, Guid DatasetId)>((
                    task.RowVersion,
                    task.CompletionRevision,
                    task.CompletionPayload,
                    ownerId ?? Guid.Empty,
                    dataset.Id));
            },
            ct);

        context.ChangeTracker.Clear();

        if (initPin.IsFailure)
        {
            return Result.Failure<Guid>(initPin.Error);
        }

        var (pinnedRowVersion, pinnedRevision, payload, orchardOwnerId, datasetId) = initPin.Value;

        var built = await BuildProjectionRowsAsync(taskId, datasetId, orchardOwnerId, payload, ct);
        if (built.IsFailure)
        {
            await AbortBuildingDatasetAsync(datasetId, ct);
            return Result.Failure<Guid>(built.Error);
        }

        var (records, photos, chunks, digest) = built.Value;
        var totalRecords = records.Count;
        var hasCurrent = payload?.Current is not null;
        long historyCount = payload?.History.Count ?? 0L;

        if (totalRecords == 0 && photos.Count == 0 && chunks.Count == 0)
        {
            if (betweenChunksHook is not null)
            {
                await betweenChunksHook(0, ct);
            }

            if (await HasFenceDriftedAsync(taskId, pinnedRowVersion, pinnedRevision, ct))
            {
                await AbortBuildingDatasetAsync(datasetId, ct);
                return Result.Failure<Guid>(CommonErrors.ConcurrencyConflict);
            }
        }
        else
        {
            var headBatch = await AppendStagedBatchAsync(datasetId, records, photos, [], ct);
            if (headBatch.IsFailure)
            {
                await AbortBuildingDatasetAsync(datasetId, ct);
                return Result.Failure<Guid>(headBatch.Error);
            }

            var chunkStep = 0;
            for (var i = 0; i < chunks.Count; i += maxChunksPerRead)
            {
                if (betweenChunksHook is not null)
                {
                    await betweenChunksHook(chunkStep, ct);
                }

                if (await HasFenceDriftedAsync(taskId, pinnedRowVersion, pinnedRevision, ct))
                {
                    await AbortBuildingDatasetAsync(datasetId, ct);
                    return Result.Failure<Guid>(CommonErrors.ConcurrencyConflict);
                }

                var slice = chunks.Skip(i).Take(maxChunksPerRead).ToList();
                var batchRes = await AppendStagedBatchAsync(datasetId, [], [], slice, ct);
                if (batchRes.IsFailure)
                {
                    await AbortBuildingDatasetAsync(datasetId, ct);
                    return Result.Failure<Guid>(batchRes.Error);
                }

                chunkStep++;
            }

            if (chunks.Count == 0 && betweenChunksHook is not null)
            {
                await betweenChunksHook(0, ct);
            }

            if (await HasFenceDriftedAsync(taskId, pinnedRowVersion, pinnedRevision, ct))
            {
                await AbortBuildingDatasetAsync(datasetId, ct);
                return Result.Failure<Guid>(CommonErrors.ConcurrencyConflict);
            }
        }

        var sealRes = await SealCandidateAsync(datasetId, ct);
        if (sealRes.IsFailure)
        {
            await AbortBuildingDatasetAsync(datasetId, ct);
            return Result.Failure<Guid>(sealRes.Error);
        }

        var valRes = await ValidateCandidateAsync(datasetId, digest, "v1", historyCount, hasCurrent, ct);
        if (valRes.IsFailure)
        {
            await AbortBuildingDatasetAsync(datasetId, ct);
            return Result.Failure<Guid>(valRes.Error);
        }

        var pubRes = await PublishValidatedCandidateAsync(
            taskId,
            datasetId,
            pinnedRowVersion,
            pinnedRevision,
            digest,
            ct);
        if (pubRes.IsFailure)
        {
            return Result.Failure<Guid>(pubRes.Error);
        }

        return Result.Success(datasetId);
    }

    private async Task<bool> HasFenceDriftedAsync(
        Guid taskId,
        byte[] expectedRowVersion,
        long expectedRevision,
        CancellationToken ct)
    {
        var current = await context.CareTasks
            .AsNoTracking()
            .Where(t => t.Id == taskId)
            .Select(t => new { t.RowVersion, t.CompletionRevision })
            .SingleOrDefaultAsync(ct);

        return current is null
            || current.CompletionRevision != expectedRevision
            || !current.RowVersion.AsSpan().SequenceEqual(expectedRowVersion);
    }

    private async Task AbortBuildingDatasetAsync(Guid datasetId, CancellationToken ct)
    {
        context.ChangeTracker.Clear();

        await lockCoordinator.ExecuteAsync<bool>(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskCompletionDataset, datasetId)],
            async innerCt =>
            {
                var dataset = await context.CareTaskCompletionDatasets
                    .SingleOrDefaultAsync(d => d.Id == datasetId, innerCt);
                if (dataset is not null)
                {
                    var aborted = dataset.Abort(timeProvider.GetUtcNow());
                    if (aborted.IsSuccess)
                    {
                        await context.SaveChangesAsync(innerCt);
                    }
                }

                return Result.Success(true);
            },
            ct);

        context.ChangeTracker.Clear();
    }

    private async Task<Result<(
        List<CareTaskCompletionProjectionRecord> Records,
        List<CareTaskCompletionProjectionPhoto> Photos,
        List<CareTaskCompletionProjectionTextChunk> Chunks,
        string ManifestDigest)>> BuildProjectionRowsAsync(
        Guid taskId,
        Guid datasetId,
        Guid ownerId,
        TaskCompletionPayload? payload,
        CancellationToken ct)
    {
        if (payload is null || payload.IsEmpty)
        {
            var emptyEquiv = WorkerCompletionSemanticEquivalenceValidator.Verify(payload, [], [], []);
            return emptyEquiv.IsSuccess
                ? Result.Success((
                    new List<CareTaskCompletionProjectionRecord>(),
                    new List<CareTaskCompletionProjectionPhoto>(),
                    new List<CareTaskCompletionProjectionTextChunk>(),
                    emptyEquiv.Value))
                : Result.Failure<(List<CareTaskCompletionProjectionRecord>, List<CareTaskCompletionProjectionPhoto>, List<CareTaskCompletionProjectionTextChunk>, string)>(
                    emptyEquiv.Error);
        }

        var latestSessionByWorker = await context.WorkerPortalSessions
            .AsNoTracking()
            .Where(s => s.CareTaskId == taskId && s.Purpose == WorkerPortalPurpose.WorkerTask && s.WorkerId != null)
            .OrderByDescending(s => s.IssuedAt)
            .Select(s => new { WorkerId = s.WorkerId!.Value, s.Id })
            .ToListAsync(ct);

        var workerSessionLookup = latestSessionByWorker
            .GroupBy(x => x.WorkerId)
            .ToDictionary(g => g.Key, g => g.First().Id);

        var attachmentIds = new List<Guid>();
        if (payload.Current is not null)
        {
            attachmentIds.AddRange(payload.Current.PhotoAttachmentIds);
        }

        foreach (var h in payload.History)
        {
            attachmentIds.AddRange(h.PhotoAttachmentIds);
        }

        var attachments = attachmentIds.Count == 0
            ? new Dictionary<Guid, ActorType>()
            : await context.Set<Attachment>()
                .AsNoTracking()
                .Where(a => attachmentIds.Contains(a.Id))
                .ToDictionaryAsync(a => a.Id, a => a.ActorType, ct);

        var records = new List<CareTaskCompletionProjectionRecord>();
        var photos = new List<CareTaskCompletionProjectionPhoto>();
        var chunks = new List<CareTaskCompletionProjectionTextChunk>();

        if (payload.Current is not null)
        {
            var curRes = AppendSingleRecordRows(
                datasetId,
                CareTaskCompletionProjectionRecord.CurrentRecordOrdinal,
                isCurrent: true,
                payload.Current,
                ownerId,
                workerSessionLookup,
                attachments,
                records,
                photos,
                chunks);
            if (curRes.IsFailure)
            {
                return Result.Failure<(List<CareTaskCompletionProjectionRecord>, List<CareTaskCompletionProjectionPhoto>, List<CareTaskCompletionProjectionTextChunk>, string)>(
                    curRes.Error);
            }
        }

        for (var i = 0; i < payload.History.Count; i++)
        {
            var histRes = AppendSingleRecordRows(
                datasetId,
                i,
                isCurrent: false,
                payload.History[i],
                ownerId,
                workerSessionLookup,
                attachments,
                records,
                photos,
                chunks);
            if (histRes.IsFailure)
            {
                return Result.Failure<(List<CareTaskCompletionProjectionRecord>, List<CareTaskCompletionProjectionPhoto>, List<CareTaskCompletionProjectionTextChunk>, string)>(
                    histRes.Error);
            }
        }

        var verify = WorkerCompletionSemanticEquivalenceValidator.Verify(payload, records, photos, chunks);
        if (verify.IsFailure)
        {
            return Result.Failure<(List<CareTaskCompletionProjectionRecord>, List<CareTaskCompletionProjectionPhoto>, List<CareTaskCompletionProjectionTextChunk>, string)>(
                verify.Error);
        }

        return Result.Success((records, photos, chunks, verify.Value));
    }

    private static Result AppendSingleRecordRows(
        Guid datasetId,
        long recordOrdinal,
        bool isCurrent,
        TaskCompletionRecord source,
        Guid ownerId,
        Dictionary<Guid, Guid> workerSessionLookup,
        Dictionary<Guid, ActorType> attachments,
        List<CareTaskCompletionProjectionRecord> records,
        List<CareTaskCompletionProjectionPhoto> photos,
        List<CareTaskCompletionProjectionTextChunk> chunks)
    {
        var notesChunkResult = WorkerCompletionTextChunker.Chunk(source.CompletionNotes);
        if (notesChunkResult.IsFailure)
        {
            return Result.Failure(notesChunkResult.Error);
        }

        var reworkChunkResult = WorkerCompletionTextChunker.Chunk(source.ReworkReason);
        if (reworkChunkResult.IsFailure)
        {
            return Result.Failure(reworkChunkResult.Error);
        }

        var rec = isCurrent
            ? CareTaskCompletionProjectionRecord.CreateCurrent(
                datasetId,
                source.CompletedAt,
                source.CompletedByWorkerId,
                source.PhotoAttachmentIds.Count,
                notesChunkResult.Value.IsNull,
                notesChunkResult.Value.ChunkCount,
                reworkChunkResult.Value.IsNull,
                reworkChunkResult.Value.ChunkCount,
                source.ReworkRequestedAt,
                source.ReworkRequestedByUserId)
            : CareTaskCompletionProjectionRecord.CreateHistory(
                datasetId,
                recordOrdinal,
                source.CompletedAt,
                source.CompletedByWorkerId,
                source.PhotoAttachmentIds.Count,
                notesChunkResult.Value.IsNull,
                notesChunkResult.Value.ChunkCount,
                reworkChunkResult.Value.IsNull,
                reworkChunkResult.Value.ChunkCount,
                source.ReworkRequestedAt,
                source.ReworkRequestedByUserId);

        records.Add(rec);

        foreach (var slice in notesChunkResult.Value.Chunks)
        {
            chunks.Add(CareTaskCompletionProjectionTextChunk.Create(
                datasetId,
                recordOrdinal,
                "completionNotes",
                slice.ChunkOrdinal,
                slice.Text));
        }

        foreach (var slice in reworkChunkResult.Value.Chunks)
        {
            chunks.Add(CareTaskCompletionProjectionTextChunk.Create(
                datasetId,
                recordOrdinal,
                "reworkReason",
                slice.ChunkOrdinal,
                slice.Text));
        }

        for (var p = 0; p < source.PhotoAttachmentIds.Count; p++)
        {
            var attId = source.PhotoAttachmentIds[p];
            var isWorkerOrigin = attachments.TryGetValue(attId, out var actorType)
                && actorType == ActorType.WorkerToken
                && source.CompletedByWorkerId.HasValue
                && workerSessionLookup.ContainsKey(source.CompletedByWorkerId.Value);

            if (isWorkerOrigin)
            {
                photos.Add(CareTaskCompletionProjectionPhoto.CreateWorkerPhoto(
                    datasetId,
                    recordOrdinal,
                    p,
                    attId,
                    workerSessionLookup[source.CompletedByWorkerId!.Value]));
            }
            else if (ownerId != Guid.Empty)
            {
                photos.Add(CareTaskCompletionProjectionPhoto.CreateOwnerPhoto(
                    datasetId,
                    recordOrdinal,
                    p,
                    attId,
                    ownerId));
            }
            else
            {
                return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
            }
        }

        return Result.Success();
    }
}
