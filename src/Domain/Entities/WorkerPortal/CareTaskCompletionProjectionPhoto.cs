using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

public sealed class CareTaskCompletionProjectionPhoto
{
    private CareTaskCompletionProjectionPhoto()
    {
    }

    private CareTaskCompletionProjectionPhoto(
        Guid datasetId,
        long recordOrdinal,
        long photoOrdinal,
        Guid attachmentId,
        CompletionPhotoProvenanceKind provenanceKind,
        Guid? sourceWorkerSessionId,
        Guid? sourceOwnerUserId)
    {
        DatasetId = datasetId;
        RecordOrdinal = recordOrdinal;
        PhotoOrdinal = photoOrdinal;
        AttachmentId = attachmentId;
        ProvenanceKind = provenanceKind;
        SourceWorkerSessionId = sourceWorkerSessionId;
        SourceOwnerUserId = sourceOwnerUserId;
    }

    public Guid DatasetId { get; private set; }

    public long RecordOrdinal { get; private set; }

    public long PhotoOrdinal { get; private set; }

    public Guid AttachmentId { get; private set; }

    public CompletionPhotoProvenanceKind ProvenanceKind { get; private set; }

    public Guid? SourceWorkerSessionId { get; private set; }

    public Guid? SourceOwnerUserId { get; private set; }

    public static CareTaskCompletionProjectionPhoto CreateWorkerPhoto(
        Guid datasetId,
        long recordOrdinal,
        long photoOrdinal,
        Guid attachmentId,
        Guid sourceWorkerSessionId)
    {
        ValidateKeys(datasetId, recordOrdinal, photoOrdinal, attachmentId);

        return new CareTaskCompletionProjectionPhoto(
            datasetId,
            recordOrdinal,
            photoOrdinal,
            attachmentId,
            CompletionPhotoProvenanceKind.WorkerSession,
            sourceWorkerSessionId == Guid.Empty ? null : sourceWorkerSessionId,
            sourceOwnerUserId: null);
    }

    public static CareTaskCompletionProjectionPhoto CreateOwnerPhoto(
        Guid datasetId,
        long recordOrdinal,
        long photoOrdinal,
        Guid attachmentId,
        Guid sourceOwnerUserId)
    {
        ValidateKeys(datasetId, recordOrdinal, photoOrdinal, attachmentId);

        return new CareTaskCompletionProjectionPhoto(
            datasetId,
            recordOrdinal,
            photoOrdinal,
            attachmentId,
            CompletionPhotoProvenanceKind.OwnerOrigin,
            sourceWorkerSessionId: null,
            sourceOwnerUserId: sourceOwnerUserId == Guid.Empty ? null : sourceOwnerUserId);
    }

    private static void ValidateKeys(Guid datasetId, long recordOrdinal, long photoOrdinal, Guid attachmentId)
    {
        if (datasetId == Guid.Empty)
        {
            throw new ArgumentException("DatasetId cannot be empty.", nameof(datasetId));
        }

        if (recordOrdinal < CareTaskCompletionProjectionRecord.CurrentRecordOrdinal
            || recordOrdinal > CareTaskCompletionDataset.MaxSafeJsonInteger)
        {
            throw new ArgumentOutOfRangeException(nameof(recordOrdinal));
        }

        if (photoOrdinal < 0 || photoOrdinal > CareTaskCompletionDataset.MaxSafeJsonInteger)
        {
            throw new ArgumentOutOfRangeException(nameof(photoOrdinal));
        }

        if (attachmentId == Guid.Empty)
        {
            throw new ArgumentException("AttachmentId cannot be empty.", nameof(attachmentId));
        }
    }
}
