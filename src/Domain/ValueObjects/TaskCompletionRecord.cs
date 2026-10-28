using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.ValueObjects;

public sealed record TaskCompletionRecord
{
    private readonly Guid[] _photoAttachmentIds;

    private TaskCompletionRecord(
        DateTimeOffset completedAt,
        Guid? completedByWorkerId,
        string? completionNotes,
        Guid[] photoAttachmentIds,
        string? reworkReason,
        DateTimeOffset? reworkRequestedAt,
        Guid? reworkRequestedByUserId)
    {
        CompletedAt = completedAt;
        CompletedByWorkerId = completedByWorkerId;
        CompletionNotes = string.IsNullOrWhiteSpace(completionNotes) ? null : completionNotes.Trim();
        _photoAttachmentIds = [.. photoAttachmentIds];
        ReworkReason = string.IsNullOrWhiteSpace(reworkReason) ? null : reworkReason.Trim();
        ReworkRequestedAt = reworkRequestedAt;
        ReworkRequestedByUserId = reworkRequestedByUserId;
    }

    public DateTimeOffset CompletedAt { get; }

    public Guid? CompletedByWorkerId { get; }

    public string? CompletionNotes { get; }

    public IReadOnlyList<Guid> PhotoAttachmentIds => Array.AsReadOnly(_photoAttachmentIds);

    public string? ReworkReason { get; }

    public DateTimeOffset? ReworkRequestedAt { get; }

    public Guid? ReworkRequestedByUserId { get; }

    public static Result<TaskCompletionRecord> Create(
        DateTimeOffset completedAt,
        Guid? completedByWorkerId,
        string? completionNotes,
        IEnumerable<Guid>? photoAttachmentIds)
    {
        if (photoAttachmentIds is null)
        {
            return Result.Failure<TaskCompletionRecord>(CareTaskErrors.CompletionReportRequired);
        }

        var photos = photoAttachmentIds.ToArray();
        if (photos.Length == 0 || photos.Any(id => id == Guid.Empty))
        {
            return Result.Failure<TaskCompletionRecord>(CareTaskErrors.CompletionReportRequired);
        }

        var distinctPhotos = photos.Distinct().ToArray();

        return Result.Success(new TaskCompletionRecord(
            completedAt,
            completedByWorkerId,
            completionNotes,
            distinctPhotos,
            reworkReason: null,
            reworkRequestedAt: null,
            reworkRequestedByUserId: null));
    }

    public static TaskCompletionRecord Restore(
        DateTimeOffset completedAt,
        Guid? completedByWorkerId,
        string? completionNotes,
        IEnumerable<Guid>? photoAttachmentIds,
        string? reworkReason = null,
        DateTimeOffset? reworkRequestedAt = null,
        Guid? reworkRequestedByUserId = null)
    {
        var photos = photoAttachmentIds?.Where(id => id != Guid.Empty).Distinct().ToArray() ?? [];
        return new TaskCompletionRecord(
            completedAt,
            completedByWorkerId,
            completionNotes,
            photos,
            reworkReason,
            reworkRequestedAt,
            reworkRequestedByUserId);
    }

    internal TaskCompletionRecord MarkReworkRequested(
        string reworkReason,
        DateTimeOffset requestedAt,
        Guid requestedByUserId)
    {
        return new TaskCompletionRecord(
            CompletedAt,
            CompletedByWorkerId,
            CompletionNotes,
            _photoAttachmentIds,
            reworkReason,
            requestedAt,
            requestedByUserId);
    }

    public bool Equals(TaskCompletionRecord? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return CompletedAt.Equals(other.CompletedAt)
            && CompletedByWorkerId == other.CompletedByWorkerId
            && string.Equals(CompletionNotes, other.CompletionNotes, StringComparison.Ordinal)
            && _photoAttachmentIds.SequenceEqual(other._photoAttachmentIds)
            && string.Equals(ReworkReason, other.ReworkReason, StringComparison.Ordinal)
            && Nullable.Equals(ReworkRequestedAt, other.ReworkRequestedAt)
            && ReworkRequestedByUserId == other.ReworkRequestedByUserId;
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(CompletedAt);
        hash.Add(CompletedByWorkerId);
        hash.Add(CompletionNotes, StringComparer.Ordinal);
        foreach (var photoId in _photoAttachmentIds)
        {
            hash.Add(photoId);
        }

        hash.Add(ReworkReason, StringComparer.Ordinal);
        hash.Add(ReworkRequestedAt);
        hash.Add(ReworkRequestedByUserId);
        return hash.ToHashCode();
    }
}

public sealed record TaskCompletionPayload
{
    private readonly TaskCompletionRecord[] _history;

    public TaskCompletionPayload(
        TaskCompletionRecord? current,
        IEnumerable<TaskCompletionRecord>? history)
    {
        Current = current;
        _history = history?.Select(r => TaskCompletionRecord.Restore(
            r.CompletedAt,
            r.CompletedByWorkerId,
            r.CompletionNotes,
            r.PhotoAttachmentIds,
            r.ReworkReason,
            r.ReworkRequestedAt,
            r.ReworkRequestedByUserId)).ToArray() ?? [];
    }

    public TaskCompletionRecord? Current { get; }

    public IReadOnlyList<TaskCompletionRecord> History => Array.AsReadOnly(_history);

    public bool IsEmpty => Current is null && _history.Length == 0;

    public static TaskCompletionPayload? Normalize(TaskCompletionPayload? payload) =>
        payload is null || payload.IsEmpty ? null : payload;

    public TaskCompletionPayload DeepCopy()
    {
        var clonedCurrent = Current is null
            ? null
            : TaskCompletionRecord.Restore(
                Current.CompletedAt,
                Current.CompletedByWorkerId,
                Current.CompletionNotes,
                Current.PhotoAttachmentIds,
                Current.ReworkReason,
                Current.ReworkRequestedAt,
                Current.ReworkRequestedByUserId);

        return new TaskCompletionPayload(clonedCurrent, _history);
    }

    public bool Equals(TaskCompletionPayload? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return Equals(Current, other.Current)
            && _history.SequenceEqual(other._history);
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Current);
        foreach (var item in _history)
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }
}
