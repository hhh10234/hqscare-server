using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.WorkerPortal.Common;

public static class WorkerRejoinQueueSpecification
{
    public static bool IsActiveQueueEntry(
        WorkerRejoinRequest request,
        int activeGeneration,
        string restoreEpoch,
        DateTimeOffset utcNow)
    {
        ArgumentNullException.ThrowIfNull(request);

        return request.InvitationGeneration == activeGeneration
            && string.Equals(request.RestoreEpoch, restoreEpoch, StringComparison.Ordinal)
            && (request.State == WorkerRejoinRequestState.Pending || request.State == WorkerRejoinRequestState.Approved)
            && request.ExpiresAt > utcNow;
    }

    public static IEnumerable<WorkerRejoinRequest> FilterAndOrder(
        IEnumerable<WorkerRejoinRequest> source,
        int activeGeneration,
        string restoreEpoch,
        DateTimeOffset utcNow)
    {
        ArgumentNullException.ThrowIfNull(source);

        return source
            .Where(r => IsActiveQueueEntry(r, activeGeneration, restoreEpoch, utcNow))
            .OrderByDescending(r => r.CreatedAt)
            .ThenBy(r => r.Id);
    }
}
