using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed record WorkerCompletionPhotoEvidence(
    Guid? OwnerId,
    Guid? WorkerId,
    Guid? WorkerSessionId)
{
    internal static Task<bool> HasCompleteProjectionPhotosAsync(
        ApplicationDbContext context,
        Guid taskId,
        Guid datasetId,
        long completionRevision,
        CompletionDatasetState state,
        Guid? ownerId,
        CancellationToken ct,
        (long HistoryCount, bool HasCurrent)? expectedHeadMetadata = null)
    {
        var unprovenPhotos = UnprovenProjectionPhotos(context, taskId, datasetId, ownerId);
        var records = context.CareTaskCompletionProjectionRecords.Where(record => record.DatasetId == datasetId);
        var incompleteRecords = records.Where(record =>
            record.PhotoCount != context.CareTaskCompletionProjectionPhotos.LongCount(photo =>
                photo.DatasetId == datasetId && photo.RecordOrdinal == record.RecordOrdinal));

        IQueryable<CareTaskCompletionDataset> datasets = context.CareTaskCompletionDatasets;
        if (expectedHeadMetadata is { } metadata)
        {
            var (historyCount, hasCurrent) = metadata;
            datasets = datasets.Where(dataset => dataset.HistoryCount == historyCount && dataset.HasCurrent == hasCurrent);
        }

        return datasets.AnyAsync(dataset => dataset.Id == datasetId
            && dataset.CareTaskId == taskId && dataset.SourceCompletionRevision == completionRevision
            && dataset.State == state
            && records.Any(record => record.RecordKind == CompletionRecordKind.Current) == dataset.HasCurrent
            && records.LongCount(record => record.RecordKind == CompletionRecordKind.History) == dataset.HistoryCount
            && !records.Any(record => record.RecordKind == CompletionRecordKind.History
                && record.RecordOrdinal >= dataset.HistoryCount)
            && !incompleteRecords.Any() && !unprovenPhotos.Any(), ct);
    }

    internal static IQueryable<CareTaskCompletionProjectionPhoto> UnprovenProjectionPhotos(
        ApplicationDbContext context,
        Guid taskId,
        Guid datasetId,
        Guid? ownerId)
    {
        var taskPhotos = TaskPhotos(context, taskId);
        var workerProof = WorkerPhotos(context, taskId, taskPhotos);
        var ownerProof = OwnerPhotos(context, ownerId, taskPhotos);

        // A correlated existence check covers the entire dataset without materializing history or issuing one query per photo.
        return context.CareTaskCompletionProjectionPhotos.AsNoTracking()
            .Where(photo => photo.DatasetId == datasetId && !context.CareTaskCompletionProjectionRecords.Any(record =>
                record.DatasetId == datasetId && record.RecordOrdinal == photo.RecordOrdinal
                && photo.PhotoOrdinal >= 0 && photo.PhotoOrdinal < record.PhotoCount
                && ((photo.ProvenanceKind == CompletionPhotoProvenanceKind.WorkerSession
                    && photo.SourceOwnerUserId == null
                    && workerProof.Any(proof => proof.AttachmentId == photo.AttachmentId
                        && proof.WorkerSessionId == photo.SourceWorkerSessionId
                        && proof.WorkerId == record.CompletedByWorkerId))
                    || (photo.ProvenanceKind == CompletionPhotoProvenanceKind.OwnerOrigin
                        && photo.SourceWorkerSessionId == null
                        && photo.SourceOwnerUserId == ownerId
                        && record.CompletedByWorkerId == null
                        && ownerProof.Any(proof => proof.Id == photo.AttachmentId)))));
    }

    internal CareTaskCompletionProjectionPhoto? Project(
        Guid datasetId,
        long recordOrdinal,
        long photoOrdinal,
        Guid attachmentId,
        Guid? completedByWorkerId,
        Guid? requiredWorkerSessionId)
    {
        if (OwnerId is { } ownerId && completedByWorkerId is null && requiredWorkerSessionId is null)
        {
            return CareTaskCompletionProjectionPhoto.CreateOwnerPhoto(datasetId, recordOrdinal, photoOrdinal, attachmentId, ownerId);
        }

        if (WorkerSessionId is { } sessionId
            && completedByWorkerId == WorkerId
            && (requiredWorkerSessionId is null || requiredWorkerSessionId == sessionId))
        {
            return CareTaskCompletionProjectionPhoto.CreateWorkerPhoto(datasetId, recordOrdinal, photoOrdinal, attachmentId, sessionId);
        }

        return null;
    }

    internal static async Task<IReadOnlyDictionary<Guid, WorkerCompletionPhotoEvidence>> ReadAsync(
        ApplicationDbContext context,
        Guid taskId,
        Guid ownerId,
        IReadOnlyCollection<Guid> attachmentIds,
        CancellationToken ct)
    {
        if (attachmentIds.Count == 0)
        {
            return new Dictionary<Guid, WorkerCompletionPhotoEvidence>();
        }

        var taskPhotos = TaskPhotos(context, taskId).Where(photo => attachmentIds.Contains(photo.Id));
        var evidence = await WorkerPhotos(context, taskId, taskPhotos)
            .ToDictionaryAsync(row => row.AttachmentId,
                row => new WorkerCompletionPhotoEvidence(null, row.WorkerId, row.WorkerSessionId), ct);

        if (ownerId != Guid.Empty)
        {
            var ownerPhotos = await OwnerPhotos(context, ownerId, taskPhotos)
                .Select(photo => photo.Id)
                .ToListAsync(ct);
            foreach (var photoId in ownerPhotos)
            {
                evidence.Add(photoId, new WorkerCompletionPhotoEvidence(ownerId, null, null));
            }
        }

        return evidence;
    }

    private static IQueryable<Attachment> TaskPhotos(ApplicationDbContext context, Guid taskId) =>
        context.Attachments.AsNoTracking()
            .Where(photo => photo.EntityType == "CareTask" && photo.EntityId == taskId
                && photo.FileType == FileType.Photo && photo.DocumentKind == DocumentKind.CompletionPhoto);

    private static IQueryable<Attachment> OwnerPhotos(
        ApplicationDbContext context, Guid? ownerId, IQueryable<Attachment> taskPhotos) =>
        taskPhotos.Where(photo => ownerId != null && ownerId != Guid.Empty
            && photo.ActorType == ActorType.User && photo.UploadedBy == ownerId
            && !context.WorkerPhotoBindings.Any(binding => binding.AttachmentId == photo.Id));

    // Completion closes the session. Its identity and generation remain evidence for owner review.
    internal static IQueryable<WorkerPhotoBinding> SubmittedWorkerPhotos(ApplicationDbContext context, Guid taskId)
    {
        var photos = TaskPhotos(context, taskId);
        return WorkerPhotos(context, taskId, photos).Where(binding =>
            context.TaskPhotoUploadReservations.Any(reservation =>
                reservation.TaskId == taskId && reservation.AttachmentId == binding.AttachmentId
                && reservation.ActorType == ActorType.WorkerToken
                && reservation.CurrentUserOwnerId == binding.WorkerId
                && reservation.WorkerSessionId == binding.WorkerSessionId
                && reservation.InvitationGeneration == binding.InvitationGeneration
                && reservation.Status == UploadReservationStatus.Referenced
                && reservation.ReferencedAt != null && reservation.PurgeClaimedAt == null
                && photos.Any(photo => photo.Id == binding.AttachmentId && photo.FileUrl == reservation.StorageKey)));
    }

    private static IQueryable<WorkerPhotoBinding> WorkerPhotos(
        ApplicationDbContext context, Guid taskId, IQueryable<Attachment> taskPhotos) =>
        from photo in taskPhotos
        join binding in context.WorkerPhotoBindings.AsNoTracking() on photo.Id equals binding.AttachmentId
        join session in context.WorkerPortalSessions.AsNoTracking() on binding.WorkerSessionId equals session.Id
        where photo.ActorType == ActorType.WorkerToken && photo.UploadedBy == null
            && binding.CareTaskId == taskId && session.CareTaskId == taskId
            && session.Purpose == WorkerPortalPurpose.WorkerTask
            && session.WorkerId == binding.WorkerId
            && session.InvitationGeneration == binding.InvitationGeneration
            && binding.InvitationGeneration > 0 && binding.WorkerSessionId != Guid.Empty && binding.WorkerId != Guid.Empty
        select binding;
}
