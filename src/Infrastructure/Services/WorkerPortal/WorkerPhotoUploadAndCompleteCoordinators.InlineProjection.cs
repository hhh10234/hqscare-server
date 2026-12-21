using HQSCare.Application.Features.WorkerPortal.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed partial class WorkerPhotoUploadAndCompleteCoordinators
{
    public Task<Result> PublishReworkAsync(CareTask task, DateTimeOffset now, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (task.CurrentCompletion is not null || task.CompletionHistory.Count == 0)
        {
            return Task.FromResult(Result.Failure(WorkerPortalErrors.ProjectionUnavailable));
        }

        return PublishInlineCompletionProjectionAsync(task, null, now, ct);
    }

    private async Task<Result> PublishInlineCompletionProjectionAsync(
        CareTask task,
        Guid? currentWorkerSessionId,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var payload = task.CompletionPayload;
        if (payload is null || payload.IsEmpty)
        {
            return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
        }

        var orchardOwnerId = await context.MemberOrchards
            .AsNoTracking()
            .Where(o => o.Id == task.MemberOrchardId)
            .Select(o => o.OwnerId)
            .SingleOrDefaultAsync(ct) ?? Guid.Empty;

        var allPhotoIds = new HashSet<Guid>();
        if (payload.Current is not null)
        {
            foreach (var p in payload.Current.PhotoAttachmentIds)
            {
                allPhotoIds.Add(p);
            }
        }

        foreach (var hist in payload.History)
        {
            foreach (var p in hist.PhotoAttachmentIds)
            {
                allPhotoIds.Add(p);
            }
        }

        var photoEvidence = await WorkerCompletionPhotoEvidence.ReadAsync(context, task.Id, orchardOwnerId, allPhotoIds, ct);

        var dataset = CareTaskCompletionDataset.CreateBuilding(task.Id, task.CompletionRevision, now);
        var records = new List<CareTaskCompletionProjectionRecord>();
        var photos = new List<CareTaskCompletionProjectionPhoto>();
        var chunks = new List<CareTaskCompletionProjectionTextChunk>();

        if (payload.Current is not null)
        {
            var curRes = AppendInlineRecordRows(
                dataset.Id,
                CareTaskCompletionProjectionRecord.CurrentRecordOrdinal,
                isCurrent: true,
                payload.Current,
                currentWorkerSessionId,
                photoEvidence,
                records,
                photos,
                chunks);
            if (curRes.IsFailure)
            {
                return curRes;
            }
        }

        for (var i = 0; i < payload.History.Count; i++)
        {
            var histRes = AppendInlineRecordRows(
                dataset.Id,
                i,
                isCurrent: false,
                payload.History[i],
                currentWorkerSessionId: null,
                photoEvidence,
                records,
                photos,
                chunks);
            if (histRes.IsFailure)
            {
                return histRes;
            }
        }

        var verify = WorkerCompletionSemanticEquivalenceValidator.Verify(payload, records, photos, chunks);
        if (verify.IsFailure)
        {
            return Result.Failure(verify.Error);
        }

        var sealRes = dataset.Seal(now);
        if (sealRes.IsFailure)
        {
            return sealRes;
        }

        long historyCount = payload.History.Count;
        var hasCurrent = payload.Current is not null;
        var validateRes = dataset.ValidateAndMarkValidated(verify.Value, "v1", historyCount, hasCurrent, now);
        if (validateRes.IsFailure)
        {
            return validateRes;
        }

        var publishDatasetRes = dataset.Publish(task.Id, verify.Value, now);
        if (publishDatasetRes.IsFailure)
        {
            return publishDatasetRes;
        }

        await context.CareTaskCompletionDatasets.AddAsync(dataset, ct);
        if (records.Count > 0)
        {
            await context.CareTaskCompletionProjectionRecords.AddRangeAsync(records, ct);
        }

        if (photos.Count > 0)
        {
            await context.CareTaskCompletionProjectionPhotos.AddRangeAsync(photos, ct);
        }

        if (chunks.Count > 0)
        {
            await context.CareTaskCompletionProjectionTextChunks.AddRangeAsync(chunks, ct);
        }

        var head = await context.CareTaskCompletionProjectionHeads
            .SingleOrDefaultAsync(h => h.CareTaskId == task.Id, ct);

        if (head is null)
        {
            head = CareTaskCompletionProjectionHead.CreateNotReady(task.Id, now);
            await context.CareTaskCompletionProjectionHeads.AddAsync(head, ct);
        }
        else if (head.ActiveDatasetId is { } prevDatasetId && prevDatasetId != dataset.Id)
        {
            var previousDataset = await context.CareTaskCompletionDatasets
                .SingleOrDefaultAsync(d => d.Id == prevDatasetId, ct);
            previousDataset?.BeginRetiredDeleting(now);
        }

        return head.PublishDataset(
            dataset.Id,
            task.CompletionRevision,
            historyCount,
            hasCurrent,
            now);
    }

    private static Result AppendInlineRecordRows(
        Guid datasetId,
        long recordOrdinal,
        bool isCurrent,
        TaskCompletionRecord source,
        Guid? currentWorkerSessionId,
        IReadOnlyDictionary<Guid, WorkerCompletionPhotoEvidence> photoEvidence,
        List<CareTaskCompletionProjectionRecord> records,
        List<CareTaskCompletionProjectionPhoto> photos,
        List<CareTaskCompletionProjectionTextChunk> chunks)
    {
        var notesChunkRes = WorkerCompletionTextChunker.Chunk(source.CompletionNotes);
        if (notesChunkRes.IsFailure)
        {
            return Result.Failure(notesChunkRes.Error);
        }

        var reworkChunkRes = WorkerCompletionTextChunker.Chunk(source.ReworkReason);
        if (reworkChunkRes.IsFailure)
        {
            return Result.Failure(reworkChunkRes.Error);
        }

        var rec = isCurrent
            ? CareTaskCompletionProjectionRecord.CreateCurrent(
                datasetId,
                source.CompletedAt,
                source.CompletedByWorkerId,
                source.PhotoAttachmentIds.Count,
                notesChunkRes.Value.IsNull,
                notesChunkRes.Value.ChunkCount,
                reworkChunkRes.Value.IsNull,
                reworkChunkRes.Value.ChunkCount,
                source.ReworkRequestedAt,
                source.ReworkRequestedByUserId)
            : CareTaskCompletionProjectionRecord.CreateHistory(
                datasetId,
                recordOrdinal,
                source.CompletedAt,
                source.CompletedByWorkerId,
                source.PhotoAttachmentIds.Count,
                notesChunkRes.Value.IsNull,
                notesChunkRes.Value.ChunkCount,
                reworkChunkRes.Value.IsNull,
                reworkChunkRes.Value.ChunkCount,
                source.ReworkRequestedAt,
                source.ReworkRequestedByUserId);

        records.Add(rec);

        foreach (var slice in notesChunkRes.Value.Chunks)
        {
            chunks.Add(CareTaskCompletionProjectionTextChunk.Create(
                datasetId,
                recordOrdinal,
                "completionNotes",
                slice.ChunkOrdinal,
                slice.Text));
        }

        foreach (var slice in reworkChunkRes.Value.Chunks)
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
                datasetId, recordOrdinal, ordinal, attachmentId, source.CompletedByWorkerId, currentWorkerSessionId);
            if (photo is null)
            {
                return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
            }

            photos.Add(photo);
        }

        return Result.Success();
    }
}
