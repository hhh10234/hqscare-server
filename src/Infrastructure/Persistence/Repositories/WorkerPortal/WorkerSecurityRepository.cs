using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class WorkerSecurityRepository(
    ApplicationDbContext context,
    TimeProvider timeProvider) : IWorkerSecurityRepository
{
    public async Task<WorkerSecurityRoot> GetSecurityRootAsync(CancellationToken ct = default)
    {
        var root = await context.WorkerSecurityRoots
            .FirstOrDefaultAsync(x => x.Id == 1, ct);

        if (root is not null)
        {
            return root;
        }

        var created = WorkerSecurityRoot.Create("default", "epoch-1", timeProvider.GetUtcNow());
        await context.WorkerSecurityRoots.AddAsync(created, ct);
        return created;
    }

    public Task<WorkerTaskSecurityState?> GetTaskSecurityStateAsync(Guid taskId, CancellationToken ct = default)
        => context.WorkerTaskSecurityStates
            .FirstOrDefaultAsync(x => x.CareTaskId == taskId, ct);

    public async Task AddTaskSecurityStateAsync(WorkerTaskSecurityState state, CancellationToken ct = default)
        => await context.WorkerTaskSecurityStates.AddAsync(state, ct);

    public Task<CareTask?> FindTaskByInvitationTokenHashAsync(string tokenHash, CancellationToken ct = default)
        => context.CareTasks
            .FirstOrDefaultAsync(x => x.InvitationTokenHash == tokenHash, ct);

    public Task<WorkerPortalSession?> GetSessionByIdAsync(Guid sessionId, CancellationToken ct = default)
        => context.WorkerPortalSessions
            .FirstOrDefaultAsync(x => x.Id == sessionId, ct);

    public Task<WorkerPortalSession?> GetSessionByAdmissionReceiptAsync(
        Guid taskId,
        string admissionReceiptId,
        CancellationToken ct = default)
        => context.WorkerPortalSessions
            .FirstOrDefaultAsync(
                x => x.CareTaskId == taskId && x.AdmissionReceiptId == admissionReceiptId,
                ct);

    public async Task AddSessionAsync(WorkerPortalSession session, CancellationToken ct = default)
        => await context.WorkerPortalSessions.AddAsync(session, ct);

    public Task<WorkerRejoinAdmissionReservation?> GetReservationByReceiptAsync(
        Guid taskId,
        string admissionReceiptId,
        CancellationToken ct = default)
        => context.WorkerRejoinAdmissionReservations
            .FirstOrDefaultAsync(
                x => x.CareTaskId == taskId && x.AdmissionReceiptId == admissionReceiptId,
                ct);

    public Task<WorkerRejoinAdmissionReservation?> GetActiveReservationByTaskAsync(
        Guid taskId,
        DateTimeOffset nowUtc,
        CancellationToken ct = default)
        => context.WorkerRejoinAdmissionReservations
            .FirstOrDefaultAsync(
                x => x.CareTaskId == taskId
                    && x.State == WorkerReservationState.Reserved
                    && x.ExpiresAt > nowUtc,
                ct);

    public Task<WorkerRejoinAdmissionReservation?> GetActiveReservationByBootstrapSidAsync(
        Guid taskId,
        Guid bootstrapSid,
        DateTimeOffset nowUtc,
        CancellationToken ct = default)
        => context.WorkerRejoinAdmissionReservations
            .FirstOrDefaultAsync(
                x => x.CareTaskId == taskId
                    && x.BootstrapSessionId == bootstrapSid
                    && x.State == WorkerReservationState.Reserved
                    && x.ExpiresAt > nowUtc,
                ct);

    public async Task AddReservationAsync(WorkerRejoinAdmissionReservation reservation, CancellationToken ct = default)
        => await context.WorkerRejoinAdmissionReservations.AddAsync(reservation, ct);

    public Task<WorkerRejoinRequest?> GetRejoinRequestByIdAsync(
        Guid taskId,
        Guid requestId,
        CancellationToken ct = default)
        => context.WorkerRejoinRequests
            .FirstOrDefaultAsync(x => x.CareTaskId == taskId && x.Id == requestId, ct);

    public async Task<WorkerRejoinRequest?> GetRejoinRequestForUpdateAsync(
        Guid taskId,
        Guid requestId,
        byte[] originalRowVersion,
        CancellationToken ct = default)
    {
        var entity = await context.WorkerRejoinRequests
            .FirstOrDefaultAsync(x => x.CareTaskId == taskId && x.Id == requestId, ct);

        if (entity is null)
        {
            return null;
        }

        if (entity.RowVersion.SequenceEqual(originalRowVersion))
        {
            context.Entry(entity).Property(nameof(WorkerRejoinRequest.RowVersion)).OriginalValue = originalRowVersion;
        }

        return entity;
    }

    public Task<WorkerRejoinRequest?> GetRejoinRequestByBootstrapSidAsync(
        Guid taskId,
        int generation,
        Guid bootstrapSid,
        CancellationToken ct = default)
        => context.WorkerRejoinRequests
            .FirstOrDefaultAsync(
                x => x.CareTaskId == taskId
                    && x.InvitationGeneration == generation
                    && x.RequesterBootstrapSid == bootstrapSid,
                ct);

    public Task<int> CountActivePublicRecoveryOccupancyAsync(
        Guid taskId,
        int generation,
        DateTimeOffset nowUtc,
        CancellationToken ct = default)
        => context.WorkerRejoinRequests
            .CountAsync(
                x => x.CareTaskId == taskId
                    && x.InvitationGeneration == generation
                    && x.SeatClass == WorkerSeatClass.Public
                    && (x.State == WorkerRejoinRequestState.Pending || x.State == WorkerRejoinRequestState.Approved)
                    && x.ExpiresAt > nowUtc,
                ct);

    public async Task<bool> HasActiveReservedSeatOccupancyAsync(
        Guid taskId,
        int generation,
        DateTimeOffset nowUtc,
        CancellationToken ct = default)
    {
        var hasReservation = await context.WorkerRejoinAdmissionReservations
            .AnyAsync(
                x => x.CareTaskId == taskId
                    && x.InvitationGeneration == generation
                    && x.State == WorkerReservationState.Reserved
                    && x.ExpiresAt > nowUtc,
                ct);

        if (hasReservation)
        {
            return true;
        }

        return await context.WorkerRejoinRequests
            .AnyAsync(
                x => x.CareTaskId == taskId
                    && x.InvitationGeneration == generation
                    && x.SeatClass == WorkerSeatClass.OwnerReserved
                    && (x.State == WorkerRejoinRequestState.Pending || x.State == WorkerRejoinRequestState.Approved)
                    && x.ExpiresAt > nowUtc,
                ct);
    }

    public async Task AddRejoinRequestAsync(WorkerRejoinRequest request, CancellationToken ct = default)
        => await context.WorkerRejoinRequests.AddAsync(request, ct);

    public async Task InvalidateGenerationCredentialsAsync(
        Guid taskId,
        int generation,
        DateTimeOffset nowUtc,
        string reason,
        CancellationToken ct = default)
    {
        var sessions = await context.WorkerPortalSessions
            .Where(x => x.CareTaskId == taskId
                && x.InvitationGeneration == generation
                && (x.State == WorkerSessionState.Active || x.State == WorkerSessionState.Consumed))
            .ToListAsync(ct);

        foreach (var session in sessions)
        {
            session.Invalidate(nowUtc, reason);
        }

        var requests = await context.WorkerRejoinRequests
            .Where(x => x.CareTaskId == taskId
                && x.InvitationGeneration == generation
                && (x.State == WorkerRejoinRequestState.Pending || x.State == WorkerRejoinRequestState.Approved))
            .ToListAsync(ct);

        foreach (var rejoinRequest in requests)
        {
            rejoinRequest.Invalidate(nowUtc);
        }

        var reservations = await context.WorkerRejoinAdmissionReservations
            .Where(x => x.CareTaskId == taskId
                && x.InvitationGeneration == generation
                && x.State == WorkerReservationState.Reserved)
            .ToListAsync(ct);

        foreach (var reservation in reservations)
        {
            reservation.Invalidate();
        }
    }

    public async Task RevokeWorkerTaskSessionsForWorkerAsync(
        Guid taskId,
        Guid workerId,
        DateTimeOffset nowUtc,
        string reason,
        CancellationToken ct = default)
    {
        var sessions = await context.WorkerPortalSessions
            .Where(x => x.CareTaskId == taskId
                && x.WorkerId == workerId
                && x.Purpose == WorkerPortalPurpose.WorkerTask
                && x.State == WorkerSessionState.Active)
            .ToListAsync(ct);

        foreach (var session in sessions)
        {
            session.Revoke(nowUtc, reason);
        }
    }

    public async Task InvalidateCompetingApprovedGrantsAsync(
        Guid taskId,
        int generation,
        Guid workerId,
        Guid redeemedRequestId,
        DateTimeOffset nowUtc,
        CancellationToken ct = default)
    {
        var competingRequests = await context.WorkerRejoinRequests
            .Where(x => x.CareTaskId == taskId
                && x.InvitationGeneration == generation
                && x.SelectedWorkerId == workerId
                && x.Id != redeemedRequestId
                && x.State == WorkerRejoinRequestState.Approved)
            .ToListAsync(ct);

        if (competingRequests.Count == 0)
        {
            return;
        }

        var sessionIds = new List<Guid>();
        foreach (var competing in competingRequests)
        {
            competing.Invalidate(nowUtc);
            if (competing.RecoverySessionId.HasValue)
            {
                sessionIds.Add(competing.RecoverySessionId.Value);
            }
        }

        if (sessionIds.Count > 0)
        {
            var recoverySessions = await context.WorkerPortalSessions
                .Where(x => sessionIds.Contains(x.Id) && x.State == WorkerSessionState.Active)
                .ToListAsync(ct);

            foreach (var session in recoverySessions)
            {
                session.Invalidate(nowUtc, "SupersededByRedeemedGrant");
            }
        }
    }
}
