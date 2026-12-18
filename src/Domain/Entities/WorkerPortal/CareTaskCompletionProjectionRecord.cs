using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

public sealed class CareTaskCompletionProjectionRecord
{
    public const long CurrentRecordOrdinal = -1L;

    private CareTaskCompletionProjectionRecord()
    {
    }

    private CareTaskCompletionProjectionRecord(
        Guid datasetId,
        long recordOrdinal,
        CompletionRecordKind recordKind,
        DateTimeOffset completedAt,
        Guid? completedByWorkerId,
        int photoCount,
        bool completionNotesIsNull,
        int completionNotesChunkCount,
        bool reworkReasonIsNull,
        int reworkReasonChunkCount,
        DateTimeOffset? reworkRequestedAt,
        Guid? reworkRequestedByUserId)
    {
        DatasetId = datasetId;
        RecordOrdinal = recordOrdinal;
        RecordKind = recordKind;
        CompletedAt = completedAt;
        CompletedByWorkerId = completedByWorkerId;
        PhotoCount = photoCount;
        CompletionNotesIsNull = completionNotesIsNull;
        CompletionNotesChunkCount = completionNotesChunkCount;
        ReworkReasonIsNull = reworkReasonIsNull;
        ReworkReasonChunkCount = reworkReasonChunkCount;
        ReworkRequestedAt = reworkRequestedAt;
        ReworkRequestedByUserId = reworkRequestedByUserId;
    }

    public Guid DatasetId { get; private set; }

    public long RecordOrdinal { get; private set; }

    public CompletionRecordKind RecordKind { get; private set; }

    public DateTimeOffset CompletedAt { get; private set; }

    public Guid? CompletedByWorkerId { get; private set; }

    public int PhotoCount { get; private set; }

    public bool CompletionNotesIsNull { get; private set; }

    public int CompletionNotesChunkCount { get; private set; }

    public bool ReworkReasonIsNull { get; private set; }

    public int ReworkReasonChunkCount { get; private set; }

    public DateTimeOffset? ReworkRequestedAt { get; private set; }

    public Guid? ReworkRequestedByUserId { get; private set; }

    public static CareTaskCompletionProjectionRecord CreateCurrent(
        Guid datasetId,
        DateTimeOffset completedAt,
        Guid? completedByWorkerId,
        int photoCount,
        bool completionNotesIsNull,
        int completionNotesChunkCount,
        bool reworkReasonIsNull,
        int reworkReasonChunkCount,
        DateTimeOffset? reworkRequestedAt = null,
        Guid? reworkRequestedByUserId = null)
    {
        ValidateCommon(
            datasetId,
            photoCount,
            completionNotesIsNull,
            completionNotesChunkCount,
            reworkReasonIsNull,
            reworkReasonChunkCount);

        return new CareTaskCompletionProjectionRecord(
            datasetId,
            CurrentRecordOrdinal,
            CompletionRecordKind.Current,
            completedAt,
            completedByWorkerId,
            photoCount,
            completionNotesIsNull,
            completionNotesChunkCount,
            reworkReasonIsNull,
            reworkReasonChunkCount,
            reworkRequestedAt,
            reworkRequestedByUserId);
    }

    public static CareTaskCompletionProjectionRecord CreateHistory(
        Guid datasetId,
        long recordOrdinal,
        DateTimeOffset completedAt,
        Guid? completedByWorkerId,
        int photoCount,
        bool completionNotesIsNull,
        int completionNotesChunkCount,
        bool reworkReasonIsNull,
        int reworkReasonChunkCount,
        DateTimeOffset? reworkRequestedAt,
        Guid? reworkRequestedByUserId)
    {
        if (recordOrdinal < 0 || recordOrdinal > CareTaskCompletionDataset.MaxSafeJsonInteger)
        {
            throw new ArgumentOutOfRangeException(nameof(recordOrdinal));
        }

        ValidateCommon(
            datasetId,
            photoCount,
            completionNotesIsNull,
            completionNotesChunkCount,
            reworkReasonIsNull,
            reworkReasonChunkCount);

        return new CareTaskCompletionProjectionRecord(
            datasetId,
            recordOrdinal,
            CompletionRecordKind.History,
            completedAt,
            completedByWorkerId,
            photoCount,
            completionNotesIsNull,
            completionNotesChunkCount,
            reworkReasonIsNull,
            reworkReasonChunkCount,
            reworkRequestedAt,
            reworkRequestedByUserId);
    }

    private static void ValidateCommon(
        Guid datasetId,
        int photoCount,
        bool completionNotesIsNull,
        int completionNotesChunkCount,
        bool reworkReasonIsNull,
        int reworkReasonChunkCount)
    {
        if (datasetId == Guid.Empty)
        {
            throw new ArgumentException("DatasetId cannot be empty.", nameof(datasetId));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(photoCount);

        if (completionNotesChunkCount < 0 || (completionNotesIsNull && completionNotesChunkCount != 0))
        {
            throw new ArgumentOutOfRangeException(nameof(completionNotesChunkCount));
        }

        if (reworkReasonChunkCount < 0 || (reworkReasonIsNull && reworkReasonChunkCount != 0))
        {
            throw new ArgumentOutOfRangeException(nameof(reworkReasonChunkCount));
        }
    }
}
