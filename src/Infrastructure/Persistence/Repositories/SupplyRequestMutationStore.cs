using HQSCare.Application.Features.SupplyRequests;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class SupplyRequestMutationStore(ApplicationDbContext db) : ISupplyRequestMutationStore
{
    public Task<Guid?> ResolveContractIdAsync(Guid requestId, CancellationToken ct) =>
        db.OrchardSupplyRequests.AsNoTracking().Where(r => r.Id == requestId).Select(r => (Guid?)r.OutputContractId).SingleOrDefaultAsync(ct);

    public async Task StagePublishedRecipientsAsync(Guid requestId, Guid actorId, DateTimeOffset occurredAt, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A contract transaction is required for recipient snapshots.");
        }
        var eventId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Fe02NotificationJobs (EventId,EventKind,TargetId,OriginalActorId,OccurredAt,Status,LeaseGeneration)
            VALUES ({eventId},{"SupplyRequestPublished"},{requestId},{actorId},{occurredAt},{"Pending"},{0L});
            INSERT INTO Fe02NotificationRecipients (EventId,RecipientId,Status)
            SELECT DISTINCT {eventId}, u.Id, {"Pending"}
            FROM Users AS u
            INNER JOIN MemberOrchards AS o ON o.OwnerId=u.Id
            WHERE o.Status='Active' AND u.IsActive=1 AND u.IsDeleted=0 AND u.Role={"OrchardOwner"};
            """, ct);
    }

    public async Task<IReadOnlySet<Guid>> GetItemIdsWithActiveCommitmentsAsync(Guid requestId, CancellationToken ct) =>
        (await db.OutputCommitments.AsNoTracking()
            .Where(c => c.DeletedAt == null && c.SupplyRequestItem!.OrchardSupplyRequestId == requestId)
            .Select(c => c.SupplyRequestItemId).Distinct().ToListAsync(ct)).ToHashSet();

    public async Task StageChangedRecipientsAsync(Guid requestId, Guid actorId, DateTimeOffset occurredAt, string message, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A contract transaction is required for recipient snapshots.");
        }
        var eventId = Guid.NewGuid();
        // G1: owners snapshotted when the request was published, plus owners holding an active commitment on it.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Fe02NotificationJobs (EventId,EventKind,TargetId,OriginalActorId,OccurredAt,Detail,Status,LeaseGeneration)
            VALUES ({eventId},{"SupplyRequestChanged"},{requestId},{actorId},{occurredAt},{message},{"Pending"},{0L});
            INSERT INTO Fe02NotificationRecipients (EventId,RecipientId,Status)
            SELECT DISTINCT {eventId}, u.Id, {"Pending"}
            FROM Users AS u
            WHERE u.IsActive=1 AND u.IsDeleted=0 AND u.Role={"OrchardOwner"} AND (
                EXISTS (SELECT 1 FROM Fe02NotificationRecipients AS r
                    INNER JOIN Fe02NotificationJobs AS j ON j.EventId=r.EventId
                    WHERE j.EventKind={"SupplyRequestPublished"} AND j.TargetId={requestId} AND r.RecipientId=u.Id)
                OR EXISTS (SELECT 1 FROM OutputCommitments AS c
                    INNER JOIN SupplyRequestItems AS i ON i.Id=c.SupplyRequestItemId
                    INNER JOIN MemberOrchards AS o ON o.Id=c.MemberOrchardId
                    WHERE i.OrchardSupplyRequestId={requestId} AND c.DeletedAt IS NULL AND o.OwnerId=u.Id));
            """, ct);
    }
}
