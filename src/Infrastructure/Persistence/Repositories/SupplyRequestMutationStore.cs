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
}
