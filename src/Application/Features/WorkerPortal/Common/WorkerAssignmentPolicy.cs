using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.WorkerPortal.Common;

// Only call with the participants and their workers loaded under the task security lock.
// Existing multi-worker tasks keep their members, but never acquire a new one.
internal static class WorkerAssignmentPolicy
{
    internal static bool Allows(CareTask task, string? phone, Guid? selectedWorkerId = null)
    {
        if (task.AssignedWorkers.Count == 0)
        {
            return true;
        }

        return !string.IsNullOrWhiteSpace(phone)
            && task.AssignedWorkers.Any(participant =>
                (selectedWorkerId is null || participant.WorkerId == selectedWorkerId)
                && participant.Worker is { } worker
                && worker.MemberOrchardId == task.MemberOrchardId
                && string.Equals(worker.PhoneNumber, phone, StringComparison.Ordinal));
    }
}
