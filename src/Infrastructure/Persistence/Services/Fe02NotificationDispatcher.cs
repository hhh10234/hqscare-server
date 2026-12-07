using System.Data;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence.Models;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Services;

internal sealed class Fe02NotificationDispatcher(ApplicationDbContext db, TimeProvider clock) : IFe02NotificationDispatcher
{
    private const int BatchSize = 100;
    private static readonly TimeSpan _leaseDuration = TimeSpan.FromSeconds(30);

    public async Task<Fe02NotificationLease?> ClaimAsync(Guid ownerId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var expires = now.Add(_leaseDuration);
        // READPAST is only valid under READ COMMITTED / REPEATABLE READ. A pooled session keeps the isolation level of its
        // previous transaction (e.g. a Serializable allocation preview), so set it explicitly instead of inheriting it.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var rows = await db.Database.SqlQuery<ClaimedJob>($"""
            UPDATE TOP (1) Fe02NotificationJobs WITH (UPDLOCK, READPAST, ROWLOCK)
            SET Status='Processing', LeaseOwner={ownerId}, LeaseGeneration=LeaseGeneration+1, LeaseExpiresAt={expires}
            OUTPUT INSERTED.EventId, INSERTED.LeaseGeneration AS Generation
            WHERE Status='Pending' OR (Status='Processing' AND LeaseExpiresAt<={now})
            """).ToListAsync(ct);
        await transaction.CommitAsync(ct);
        var row = rows.SingleOrDefault();
        return row is null ? null : new Fe02NotificationLease(row.EventId, ownerId, row.Generation);
    }

    public async Task<Fe02NotificationBatchResult?> ProcessAsync(Fe02NotificationLease lease, CancellationToken ct)
    {
        // Explicit level for the same reason as ClaimAsync: never run this batch under an inherited Serializable session.
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
        var now = clock.GetUtcNow();
        // Hold the job row lock until notification inserts and recipient progress commit together.
        var jobs = await db.Set<Fe02NotificationJob>().FromSqlInterpolated($"""
            SELECT * FROM Fe02NotificationJobs WITH (UPDLOCK, ROWLOCK)
            WHERE EventId={lease.EventId} AND Status='Processing' AND LeaseOwner={lease.OwnerId}
                AND LeaseGeneration={lease.Generation} AND LeaseExpiresAt>{now}
            """).AsTracking().ToListAsync(ct);
        var job = jobs.SingleOrDefault();
        if (job is null) { return null; }
        // A scoped dispatcher can process consecutive batches after a separate SQL lease update.
        // Tracking identity resolution does not refresh an already tracked job from the locking SELECT.
        await db.Entry(job).ReloadAsync(ct);
        if (job.Status != Fe02NotificationJobStatus.Processing || job.LeaseOwner != lease.OwnerId ||
            job.LeaseGeneration != lease.Generation || job.LeaseExpiresAt is not { } leaseExpiresAt || leaseExpiresAt <= now)
        {
            return null;
        }
        var recipients = await db.Set<Fe02NotificationRecipient>().Where(r => r.EventId == lease.EventId &&
            r.Status == Fe02NotificationRecipientStatus.Pending).OrderBy(r => r.RecipientId).Take(BatchSize).ToListAsync(ct);
        var ids = recipients.Select(r => r.RecipientId).ToArray();
        var activeUsers = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id) && u.IsActive)
            .Select(u => new { u.Id, u.Role }).ToListAsync(ct);
        var eligibleOwners = job.EventKind == Fe02NotificationEventKind.SupplyRequestPublished
            ? await db.MemberOrchards.AsNoTracking().Where(o => o.OwnerId != null && ids.Contains(o.OwnerId.Value) && o.Status == OrchardStatus.Active)
                .Select(o => o.OwnerId!.Value).Distinct().ToListAsync(ct) : [];
        var eligible = activeUsers.Where(u => job.EventKind switch
            {
                Fe02NotificationEventKind.SupplyRequestPublished => u.Role == "OrchardOwner" && eligibleOwners.Contains(u.Id),
                // Recipients were snapshotted from the owners involved in the contract; only their role is re-checked.
                Fe02NotificationEventKind.OutputContractEnded or Fe02NotificationEventKind.SupplyRequestChanged or
                    Fe02NotificationEventKind.OutputContractAmended => u.Role == "OrchardOwner",
                _ => u.Role == "CooperativeRepresentative"
            }).Select(u => u.Id).ToHashSet();
        var delivered = 0;
        foreach (var recipient in recipients)
        {
            recipient.ProcessedAt = now;
            if (!eligible.Contains(recipient.RecipientId))
            {
                recipient.Status = Fe02NotificationRecipientStatus.Skipped;
                continue;
            }
            var (eventType, message, entityType) = job.EventKind switch
            {
                Fe02NotificationEventKind.SupplyRequestPublished =>
                    ("SupplyRequestPublished", "A supply request has been published.", "OrchardSupplyRequest"),
                Fe02NotificationEventKind.OutputContractEnded =>
                    ("OutputContractEnded", "The output contract of this supply request has ended; no further commitments or lots are accepted.",
                        "OrchardSupplyRequest"),
                Fe02NotificationEventKind.SupplyRequestChanged => ("SupplyRequestChanged", job.Detail!, "OrchardSupplyRequest"),
                Fe02NotificationEventKind.DeliveryChanged => ("DeliveryChanged", job.Detail!, "DeliveryLot"),
                Fe02NotificationEventKind.CommitmentChanged => ("CommitmentChanged", job.Detail!, "OutputCommitment"),
                Fe02NotificationEventKind.OutputContractAmended => ("OutputContractAmended", job.Detail!, "OutputContract"),
                _ => ("DeliveryRecorded", "A delivery lot has been recorded.", "DeliveryLot")
            };
            var notification = Notification.Create(recipient.RecipientId, eventType, message, now, entityType, job.TargetId);
            db.Notifications.Add(notification);
            recipient.NotificationId = notification.Id;
            recipient.Status = Fe02NotificationRecipientStatus.Delivered;
            delivered++;
        }
        var more = await db.Set<Fe02NotificationRecipient>().AnyAsync(r => r.EventId == job.EventId &&
            r.Status == Fe02NotificationRecipientStatus.Pending && !ids.Contains(r.RecipientId), ct);
        job.Status = more ? Fe02NotificationJobStatus.Pending : Fe02NotificationJobStatus.Completed;
        job.LeaseOwner = null;
        job.LeaseExpiresAt = null;
        await db.SaveChangesAsync(ct);
        var commitTime = clock.GetUtcNow();
        var fenced = await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE Fe02NotificationJobs SET Status=Status
            WHERE EventId={lease.EventId} AND LeaseGeneration={lease.Generation}
                AND {commitTime} < {leaseExpiresAt}
            """, ct);
        if (fenced != 1)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            db.ChangeTracker.Clear();
            return null;
        }
        await transaction.CommitAsync(ct);
        return new Fe02NotificationBatchResult(delivered, recipients.Count - delivered, !more, now - job.OccurredAt);
    }

    private sealed class ClaimedJob
    {
        public Guid EventId { get; set; }
        public long Generation { get; set; }
    }
}
