using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class CareTaskCompletionDataset : BaseEntity
{
    public const long MaxSafeJsonInteger = 9_007_199_254_740_991L;
    public const int MaxDigestLength = 128;
    public const int MaxSerializerVersionLength = 32;

    private CareTaskCompletionDataset()
    {
    }

    private CareTaskCompletionDataset(
        Guid id,
        Guid careTaskId,
        long sourceCompletionRevision,
        DateTimeOffset createdAt)
        : base(id)
    {
        CareTaskId = careTaskId;
        SourceCompletionRevision = sourceCompletionRevision;
        State = CompletionDatasetState.Building;
        HistoryCount = 0;
        HasCurrent = false;
        CreatedAt = createdAt;
    }

    public Guid CareTaskId { get; private set; }

    public long SourceCompletionRevision { get; private set; }

    public CompletionDatasetState State { get; private set; }

    public string? ManifestDigest { get; private set; }

    public string? SerializerVersion { get; private set; }

    public long HistoryCount { get; private set; }

    public bool HasCurrent { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? SealedAt { get; private set; }

    public DateTimeOffset? ValidatedAt { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public DateTimeOffset? RetiredAt { get; private set; }

    public DateTimeOffset? AbortedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static CareTaskCompletionDataset CreateBuilding(
        Guid careTaskId,
        long sourceCompletionRevision,
        DateTimeOffset createdAt)
    {
        if (careTaskId == Guid.Empty)
        {
            throw new ArgumentException("CareTaskId cannot be empty.", nameof(careTaskId));
        }

        if (sourceCompletionRevision < 0 || sourceCompletionRevision > MaxSafeJsonInteger)
        {
            throw new ArgumentOutOfRangeException(nameof(sourceCompletionRevision));
        }

        return new CareTaskCompletionDataset(Guid.NewGuid(), careTaskId, sourceCompletionRevision, createdAt);
    }

    public Result CanStageBatchWrite() =>
        State == CompletionDatasetState.Building
            ? Result.Success()
            : Result.Failure(WorkerPortalErrors.ProjectionUnavailable);

    public Result Seal(DateTimeOffset? sealedAt = null)
    {
        if (State != CompletionDatasetState.Building)
        {
            return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
        }

        State = CompletionDatasetState.Sealed;
        SealedAt = sealedAt;
        return Result.Success();
    }

    public Result ValidateAndMarkValidated(
        string manifestDigest,
        string serializerVersion,
        long historyCount,
        bool hasCurrent,
        DateTimeOffset? validatedAt = null)
    {
        if (State != CompletionDatasetState.Sealed
            || string.IsNullOrWhiteSpace(manifestDigest)
            || manifestDigest.Trim().Length > MaxDigestLength
            || string.IsNullOrWhiteSpace(serializerVersion)
            || serializerVersion.Trim().Length > MaxSerializerVersionLength
            || historyCount < 0
            || historyCount > MaxSafeJsonInteger)
        {
            return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
        }

        State = CompletionDatasetState.Validated;
        ManifestDigest = manifestDigest.Trim();
        SerializerVersion = serializerVersion.Trim();
        HistoryCount = historyCount;
        HasCurrent = hasCurrent;
        ValidatedAt = validatedAt;
        return Result.Success();
    }

    public Result CanPublish(Guid careTaskId, string manifestDigest)
    {
        if (State != CompletionDatasetState.Validated
            || CareTaskId != careTaskId
            || string.IsNullOrWhiteSpace(ManifestDigest)
            || string.IsNullOrWhiteSpace(manifestDigest)
            || !string.Equals(ManifestDigest, manifestDigest, StringComparison.Ordinal))
        {
            return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
        }

        return Result.Success();
    }

    public Result Publish(Guid careTaskId, string manifestDigest, DateTimeOffset publishedAt)
    {
        var gate = CanPublish(careTaskId, manifestDigest);
        if (gate.IsFailure)
        {
            return gate;
        }

        State = CompletionDatasetState.Published;
        PublishedAt = publishedAt;
        return Result.Success();
    }

    public Result BeginRetiredDeleting(DateTimeOffset retiredAt)
    {
        if (State == CompletionDatasetState.RetiredDeleting)
        {
            return Result.Success();
        }

        State = CompletionDatasetState.RetiredDeleting;
        RetiredAt ??= retiredAt;
        return Result.Success();
    }

    public Result Abort(DateTimeOffset? abortedAt = null)
    {
        if (State is CompletionDatasetState.Published or CompletionDatasetState.RetiredDeleting)
        {
            return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
        }

        if (State == CompletionDatasetState.Aborted)
        {
            return Result.Success();
        }

        State = CompletionDatasetState.Aborted;
        AbortedAt ??= abortedAt;
        return Result.Success();
    }
}
