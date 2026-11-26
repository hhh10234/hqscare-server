using System.Data;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class WorkerPiiRetentionStore(ApplicationDbContext context) : IWorkerPiiRetentionStore
{
    private const int BatchSize = 100;

    public async Task<int> RedactExpiredJoinIntentsBatchAsync(DateTimeOffset utcNow, CancellationToken ct = default)
    {
        var expired = await context.WorkerPortalSessions
            .Where(x => x.Purpose == WorkerPortalPurpose.WorkerJoin
                && x.ExpiresAt <= utcNow
                && x.IntentRedactedAt == null)
            .OrderBy(x => x.ExpiresAt)
            .ThenBy(x => x.Id)
            .Take(BatchSize)
            .ToListAsync(ct);

        if (expired.Count == 0)
        {
            return 0;
        }

        foreach (var session in expired)
        {
            session.RedactAttemptIntent(utcNow);
        }

        await context.SaveChangesAsync(ct);
        return expired.Count;
    }

    public async Task<int> RedactExpiredRecoveryCopiesBatchAsync(DateTimeOffset utcNow, CancellationToken ct = default)
    {
        var cutoffForUnresolvedExpiry = utcNow.AddDays(-7);

        var due = await context.WorkerRejoinRequests
            .Where(x => x.PiiRedactedAt == null
                && ((x.PiiDeleteDueAt != null && x.PiiDeleteDueAt <= utcNow)
                    || ((x.State == WorkerRejoinRequestState.Pending || x.State == WorkerRejoinRequestState.Approved)
                        && x.ExpiresAt <= cutoffForUnresolvedExpiry)))
            .OrderBy(x => x.PiiDeleteDueAt ?? x.ExpiresAt)
            .ThenBy(x => x.Id)
            .Take(BatchSize)
            .ToListAsync(ct);

        if (due.Count == 0)
        {
            return 0;
        }

        foreach (var request in due)
        {
            if (request.State is WorkerRejoinRequestState.Pending or WorkerRejoinRequestState.Approved)
            {
                request.MarkExpired(utcNow);
            }

            request.RedactPii(utcNow);
        }

        await context.SaveChangesAsync(ct);
        return due.Count;
    }

    public async Task<bool> HasPendingRedactionsAsync(DateTimeOffset utcNow, CancellationToken ct = default)
    {
        var hasJoinPending = await context.WorkerPortalSessions
            .AnyAsync(
                x => x.Purpose == WorkerPortalPurpose.WorkerJoin
                    && x.ExpiresAt <= utcNow
                    && x.IntentRedactedAt == null,
                ct);

        if (hasJoinPending)
        {
            return true;
        }

        var cutoffForUnresolvedExpiry = utcNow.AddDays(-7);
        return await context.WorkerRejoinRequests
            .AnyAsync(
                x => x.PiiRedactedAt == null
                    && ((x.PiiDeleteDueAt != null && x.PiiDeleteDueAt <= utcNow)
                        || ((x.State == WorkerRejoinRequestState.Pending || x.State == WorkerRejoinRequestState.Approved)
                            && x.ExpiresAt <= cutoffForUnresolvedExpiry)),
                ct);
    }

    public async Task<string> RotateRestoreEpochAndPurgePreRestoreAsync(
        string newRestoreEpoch,
        DateTimeOffset utcNow,
        CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(newRestoreEpoch);
        var trimmedEpoch = newRestoreEpoch.Trim();

        await using var tx = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);

        var root = await context.WorkerSecurityRoots.FirstOrDefaultAsync(x => x.Id == 1, ct);
        if (root is null)
        {
            root = WorkerSecurityRoot.Create("default", trimmedEpoch, utcNow);
            await context.WorkerSecurityRoots.AddAsync(root, ct);
        }
        else
        {
            root.RotateEpoch(trimmedEpoch, utcNow);
        }

        var taskStates = await context.WorkerTaskSecurityStates
            .Where(x => x.RestoreEpoch != trimmedEpoch)
            .ToListAsync(ct);

        foreach (var state in taskStates)
        {
            state.CloseForRestore(trimmedEpoch, utcNow);
        }

        var activeInvitationTasks = await context.CareTasks
            .Where(x => x.IsInvitationActive)
            .ToListAsync(ct);

        foreach (var task in activeInvitationTasks)
        {
            task.DeactivateInvitation();
        }

        var sessions = await context.WorkerPortalSessions
            .Where(x => x.RestoreEpoch != trimmedEpoch)
            .ToListAsync(ct);

        foreach (var session in sessions)
        {
            session.InvalidateForRestore(utcNow);
        }

        var rejoinRequests = await context.WorkerRejoinRequests
            .Where(x => x.RestoreEpoch != trimmedEpoch)
            .ToListAsync(ct);

        foreach (var request in rejoinRequests)
        {
            request.InvalidateAndRedactForRestore(utcNow);
        }

        var reservations = await context.WorkerRejoinAdmissionReservations
            .Where(x => x.RestoreEpoch != trimmedEpoch)
            .ToListAsync(ct);

        foreach (var reservation in reservations)
        {
            reservation.InvalidateForRestore();
        }

        await context.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return trimmedEpoch;
    }
}
