using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.WorkerPortal;
using HQSCare.Application.Features.WorkerPortal.Contracts;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class WorkerPortalQueries(ApplicationDbContext context) : IWorkerPortalQueries
{
    public async Task<PaginatedList<WorkerRejoinRequestItemResponse>> GetOwnerRejoinRequestsAsync(
        Guid taskId,
        Guid ownerId,
        int pageNumber,
        int pageSize,
        DateTimeOffset utcNow,
        CancellationToken ct = default)
    {
        var taskRowVersionBytes = await context.CareTasks
            .AsNoTracking()
            .Where(t => t.Id == taskId)
            .Select(t => t.RowVersion)
            .FirstOrDefaultAsync(ct);

        var taskRowVersion = taskRowVersionBytes is { Length: > 0 }
            ? RowVersionHelper.ToBase64(taskRowVersionBytes)
            : string.Empty;

        var root = await context.WorkerSecurityRoots
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == 1, ct);

        var activeEpoch = root?.RestoreEpoch ?? "epoch-1";

        var state = await context.WorkerTaskSecurityStates
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.CareTaskId == taskId, ct);

        if (state is null
            || state.IsClosed
            || !string.Equals(state.RestoreEpoch, activeEpoch, StringComparison.Ordinal))
        {
            return new PaginatedList<WorkerRejoinRequestItemResponse>([], 0, pageNumber, pageSize);
        }

        var baseQuery = context.WorkerRejoinRequests
            .AsNoTracking()
            .Where(r => r.CareTaskId == taskId
                && r.InvitationGeneration == state.InvitationGeneration
                && r.RestoreEpoch == activeEpoch
                && (r.State == WorkerRejoinRequestState.Pending || r.State == WorkerRejoinRequestState.Approved)
                && r.ExpiresAt > utcNow);

        var totalCount = await baseQuery.CountAsync(ct);

        var items = await baseQuery
            .OrderByDescending(r => r.CreatedAt)
            .ThenBy(r => r.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var dtos = items
            .Select(r => new WorkerRejoinRequestItemResponse(
                RequestId: r.Id,
                RequestedName: r.RequestedName ?? string.Empty,
                RequestedPhone: r.RequestedPhone ?? string.Empty,
                Status: r.State.ToString(),
                SeatClass: r.SeatClass.ToString(),
                CreatedAt: r.CreatedAt,
                ExpiresAt: r.ExpiresAt,
                RequestRowVersion: RowVersionHelper.ToBase64(r.RowVersion),
                TaskRowVersion: taskRowVersion))
            .ToList();

        return new PaginatedList<WorkerRejoinRequestItemResponse>(dtos, totalCount, pageNumber, pageSize);
    }
}
