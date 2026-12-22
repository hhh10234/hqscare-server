using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class CareTaskCompletionProjectionHead
{
    private CareTaskCompletionProjectionHead()
    {
    }

    private CareTaskCompletionProjectionHead(Guid careTaskId, DateTimeOffset updatedAt)
    {
        CareTaskId = careTaskId;
        Status = ProjectionHeadStatus.NotReady;
        ActiveDatasetId = null;
        CoveredCompletionRevision = 0;
        HistoryCount = 0;
        HasCurrent = false;
        UpdatedAt = updatedAt;
    }

    public Guid CareTaskId { get; private set; }

    public ProjectionHeadStatus Status { get; private set; }

    public Guid? ActiveDatasetId { get; private set; }

    public long CoveredCompletionRevision { get; private set; }

    public long HistoryCount { get; private set; }

    public bool HasCurrent { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public byte[] RowVersion { get; private set; } = [];

    public static CareTaskCompletionProjectionHead CreateNotReady(Guid careTaskId, DateTimeOffset updatedAt)
    {
        if (careTaskId == Guid.Empty)
        {
            throw new ArgumentException("CareTaskId cannot be empty.", nameof(careTaskId));
        }

        return new CareTaskCompletionProjectionHead(careTaskId, updatedAt);
    }

    public Result PublishDataset(
        Guid activeDatasetId,
        long coveredCompletionRevision,
        long historyCount,
        bool hasCurrent,
        DateTimeOffset updatedAt)
    {
        if (activeDatasetId == Guid.Empty
            || coveredCompletionRevision < 0
            || coveredCompletionRevision > CareTaskCompletionDataset.MaxSafeJsonInteger
            || historyCount < 0
            || historyCount > CareTaskCompletionDataset.MaxSafeJsonInteger)
        {
            return Result.Failure(WorkerPortalErrors.ProjectionUnavailable);
        }

        ActiveDatasetId = activeDatasetId;
        Status = ProjectionHeadStatus.Ready;
        CoveredCompletionRevision = coveredCompletionRevision;
        HistoryCount = historyCount;
        HasCurrent = hasCurrent;
        UpdatedAt = updatedAt;
        return Result.Success();
    }

    public void MarkNotReady(DateTimeOffset updatedAt)
    {
        Status = ProjectionHeadStatus.NotReady;
        ActiveDatasetId = null;
        UpdatedAt = updatedAt;
    }
}
