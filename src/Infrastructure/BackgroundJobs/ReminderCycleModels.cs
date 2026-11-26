using HQSCare.Domain.Enums;

namespace HQSCare.Infrastructure.BackgroundJobs;

public enum NotificationPersistenceOutcome
{
    Created = 0,
    Deduplicated = 1
}

public sealed class CoordinationLockLease : IAsyncDisposable
{
    private Func<ValueTask>? _releaseAsync;

    private CoordinationLockLease(bool shouldProceed, bool isAcquired, Func<ValueTask>? releaseAsync)
    {
        ShouldProceed = shouldProceed;
        IsAcquired = isAcquired;
        _releaseAsync = releaseAsync;
    }

    public bool ShouldProceed { get; }

    public bool IsAcquired { get; }

    public static CoordinationLockLease Acquired(Func<ValueTask> releaseAsync) =>
        new(shouldProceed: true, isAcquired: true, releaseAsync);

    public static CoordinationLockLease FallbackProceed() =>
        new(shouldProceed: true, isAcquired: false, releaseAsync: null);

    public static CoordinationLockLease NotAcquired() =>
        new(shouldProceed: false, isAcquired: false, releaseAsync: null);

    public async ValueTask DisposeAsync()
    {
        var release = Interlocked.Exchange(ref _releaseAsync, null);
        if (release is null)
        {
            return;
        }

        try
        {
            await release();
        }
        catch (Exception)
        {
            // Lock TTL guarantees automatic expiry; never propagate release failures.
        }
    }
}

public sealed record ReminderCycleResult(
    Guid NextCursorId,
    bool ContinuationPending,
    int EvaluatedCount,
    int CreatedCount,
    int DeduplicatedCount,
    int SuppressedCount,
    int SkippedCount,
    int FailedCount);

public sealed record LinkedCareTaskSnapshot(
    Guid TaskId,
    Guid? ExpectedCareId,
    CareTaskStatus Status,
    DateTimeOffset? VerifiedAt);

public sealed record AppliedOneTimeAdjustmentSnapshot(
    Guid AdjustmentId,
    Guid? TargetCropSeasonStageId,
    Guid CareActionId,
    bool IsApplied,
    DateOnly? NewOneTimeDate,
    DateTimeOffset? AppliedAt);

public sealed record CareDueReminderCandidate(
    Guid ExpectedCareId,
    DateOnly ExpectedDate,
    string CareType,
    CareActionRecurrence Recurrence,
    Guid CropSeasonStageId,
    CropSeasonStageStatus StageStatus,
    Guid CropSeasonId,
    string SeasonName,
    CropSeasonStatus SeasonStatus,
    string? ZoneName,
    OrchardStatus OrchardStatus,
    Guid? OwnerId,
    bool OwnerIsActive,
    bool OwnerIsDeleted,
    Guid CareActionId,
    IReadOnlyList<LinkedCareTaskSnapshot> LinkedTasks,
    IReadOnlyList<AppliedOneTimeAdjustmentSnapshot> Adjustments);

public sealed record StageReviewSnapshot(
    Guid ReviewId,
    StageReviewDecision Decision,
    DateOnly ReviewDate,
    DateOnly? NextReviewDate);

public sealed record StageReviewReminderCandidate(
    Guid CropSeasonStageId,
    string StageName,
    CropSeasonStageStatus StageStatus,
    DateOnly ExpectedReviewDate,
    Guid CropSeasonId,
    string SeasonName,
    CropSeasonStatus SeasonStatus,
    string? ZoneName,
    OrchardStatus OrchardStatus,
    Guid? OwnerId,
    bool OwnerIsActive,
    bool OwnerIsDeleted,
    IReadOnlyList<StageReviewSnapshot> Reviews);
