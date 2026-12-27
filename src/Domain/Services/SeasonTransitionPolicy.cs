using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Services;

public sealed record SeasonTransitionTask(Guid TaskId, CareTaskStatus Status, Guid? TargetActionId, string? CancellationReason);

public sealed record SeasonTransitionSnapshot(
    Guid SeasonId, Guid SourceVersionId, Guid TargetVersionId, Guid OwnerId, CropSeasonStatus Status,
    DateOnly StartDate, DateOnly? EndDate, bool TargetAvailable, string Revision);

public static class SeasonTransitionPolicy
{
    public static bool CanExecute(
        SeasonTransitionSnapshot approved, SeasonTransitionSnapshot current, DateOnly today,
        Guid confirmingOwner, Guid? cooperativeApprover, string? reason,
        IReadOnlyDictionary<Guid, CareTaskStatus> tasks, IReadOnlySet<Guid> targetActions,
        IReadOnlyCollection<SeasonTransitionTask> decisions)
    {
        if (current != approved || current.Status != CropSeasonStatus.Active || !current.TargetAvailable
            || today < current.StartDate || today > current.EndDate
            || current.SeasonId == Guid.Empty || current.SourceVersionId == Guid.Empty
            || current.TargetVersionId == Guid.Empty || current.SourceVersionId == current.TargetVersionId
            || confirmingOwner == Guid.Empty || confirmingOwner != current.OwnerId
            || cooperativeApprover.GetValueOrDefault() == Guid.Empty || string.IsNullOrWhiteSpace(reason)
            || string.IsNullOrWhiteSpace(current.Revision) || tasks.Count != decisions.Count)
        {
            return false;
        }

        var seen = new HashSet<Guid>();
        foreach (var decision in decisions)
        {
            if (!seen.Add(decision.TaskId) || !tasks.TryGetValue(decision.TaskId, out var status)
                || status != decision.Status)
            {
                return false;
            }

            var mapped = decision.TargetActionId is { } id && id != Guid.Empty && targetActions.Contains(id);
            var cancel = !string.IsNullOrWhiteSpace(decision.CancellationReason);
            var valid = status switch
            {
                CareTaskStatus.Verified or CareTaskStatus.Completed or CareTaskStatus.Cancelled =>
                    decision.TargetActionId is null && !cancel,
                CareTaskStatus.InProgress => mapped && !cancel,
                CareTaskStatus.Scheduled or CareTaskStatus.PendingScheduling =>
                    cancel ? decision.TargetActionId is null : mapped,
                _ => false
            };
            if (!valid)
            {
                return false;
            }
        }

        return true;
    }
}
