using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed partial class WorkerCompletionProjectionCoordinators
{
    private sealed record PinnedCompletionSource(byte[] RowVersion, long CompletionRevision, string? CompletionPayload, Guid? OwnerId);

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

        var initPin = await lockCoordinator.ExecuteAsync<(PinnedCompletionSource Source, Guid DatasetId)>(
            [new WorkerPortalLockRequest(WorkerPortalLockResourceKind.CareTaskSecurity, taskId)],
            async innerCt =>
            {
                // Read the stored text and its fence together, before EF invokes the lossy completion converter.
                var task = await context.Database.SqlQuery<PinnedCompletionSource>($"""
                    SELECT task.RowVersion, task.CompletionRevision, task.CompletionPayload, orchard.OwnerId
                    FROM dbo.CareTasks AS task
                    INNER JOIN dbo.MemberOrchards AS orchard ON task.MemberOrchardId = orchard.Id
                    WHERE task.Id = {taskId}
                    """).SingleOrDefaultAsync(innerCt);
                if (task is null)
                {
                    return Result.Failure<(PinnedCompletionSource Source, Guid DatasetId)>(
                        CareTaskErrors.NotFound(taskId));
                }

                var dataset = CareTaskCompletionDataset.CreateBuilding(
                    taskId,
                    task.CompletionRevision,
                    timeProvider.GetUtcNow());
                await context.CareTaskCompletionDatasets.AddAsync(dataset, innerCt);
                await context.SaveChangesAsync(innerCt);

                return Result.Success((Source: task, DatasetId: dataset.Id));
            },
            ct);

        context.ChangeTracker.Clear();

        if (initPin.IsFailure)
        {
            return Result.Failure<Guid>(initPin.Error);
        }

        var (source, datasetId) = initPin.Value;
        var (pinnedRowVersion, pinnedRevision, rawPayload, ownerId) = source;
        if (!RawCompletionPayloadValidator.ValidateRawJson(rawPayload).IsValid)
        {
            await AbortBuildingDatasetAsync(datasetId, ct);
            return Result.Failure<Guid>(WorkerPortalErrors.ProjectionUnavailable);
        }

        var pinnedPayload = await context.CareTasks.AsNoTracking()
            .Where(t => t.Id == taskId && t.RowVersion == pinnedRowVersion)
            .Select(t => new { t.CompletionPayload })
            .SingleOrDefaultAsync(ct);
        if (pinnedPayload is null)
        {
            await AbortBuildingDatasetAsync(datasetId, ct);
            return Result.Failure<Guid>(CommonErrors.ConcurrencyConflict);
        }

        var payload = pinnedPayload.CompletionPayload;
        var built = await BuildProjectionRowsAsync(taskId, datasetId, ownerId ?? Guid.Empty, payload, ct);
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

        var attachmentIds = new List<Guid>();
        if (payload.Current is not null)
        {
            attachmentIds.AddRange(payload.Current.PhotoAttachmentIds);
        }

        foreach (var h in payload.History)
        {
            attachmentIds.AddRange(h.PhotoAttachmentIds);
        }

        var photoEvidence = await WorkerCompletionPhotoEvidence.ReadAsync(context, taskId, ownerId, attachmentIds, ct);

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
                photoEvidence,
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
                photoEvidence,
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
        IReadOnlyDictionary<Guid, WorkerCompletionPhotoEvidence> photoEvidence,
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

        for (var ordinal = 0; ordinal < source.PhotoAttachmentIds.Count; ordinal++)
        {
            var attachmentId = source.PhotoAttachmentIds[ordinal];
            var photo = photoEvidence.GetValueOrDefault(attachmentId)?.Project(
                datasetId, recordOrdinal, ordinal, attachmentId, source.CompletedByWorkerId, requiredWorkerSessionId: null);
            if (photo is null)
            {
                return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
            }

            photos.Add(photo);
        }

        return Result.Success();
    }
}
