using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.WorkerPortal.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;

namespace HQSCare.Application.Features.WorkerPortal;

public interface IWorkerPortalQueries
{
    Task<PaginatedList<WorkerRejoinRequestItemDto>> GetOwnerRejoinRequestsAsync(
        Guid taskId,
        Guid ownerId,
        int pageNumber,
        int pageSize,
        DateTimeOffset utcNow,
        CancellationToken ct = default);
}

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
