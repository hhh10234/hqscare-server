using HQSCare.Application.Features.OutputContracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class OutputContractClosureStore(ApplicationDbContext db) : IOutputContractClosureStore
{
    public async Task<IReadOnlyList<SupplementaryRequest>> GetOpenSupplementaryRequestsAsync(Guid contractId, CancellationToken ct) =>
        await db.SupplementaryRequests
            .Where(s => s.Status == SupplementaryRequestStatus.Open && s.ContractItem!.OutputContractId == contractId)
            .OrderBy(s => s.Id)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<CommitmentAdjustmentRequest>> GetPendingAdjustmentsAsync(Guid contractId, CancellationToken ct) =>
        await db.CommitmentAdjustmentRequests
            .Where(r => r.Status == CommitmentAdjustmentStatus.Pending && r.OutputCommitment!.SupplyRequestItem!.ContractItem!.OutputContractId == contractId)
            .OrderBy(r => r.Id)
            .ToListAsync(ct);

    public async Task StageContractEndedRecipientsAsync(Guid contractId, Guid actorId, DateTimeOffset occurredAt, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A contract transaction is required for recipient snapshots.");
        }

        // One job per supply request that was ever published, so each notification opens a record the owner may read (MSG-94).
        var requestIds = await db.OrchardSupplyRequests.AsNoTracking()
            .Where(r => r.OutputContractId == contractId && r.PublishedDate != null)
            .OrderBy(r => r.Id).Select(r => r.Id).ToListAsync(ct);
        foreach (var requestId in requestIds)
        {
            var eventId = Guid.NewGuid();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO Fe02NotificationJobs (EventId,EventKind,TargetId,OriginalActorId,OccurredAt,Status,LeaseGeneration)
                VALUES ({eventId},{"OutputContractEnded"},{requestId},{actorId},{occurredAt},{"Pending"},{0L});
                INSERT INTO Fe02NotificationRecipients (EventId,RecipientId,Status)
                SELECT DISTINCT {eventId}, u.Id, {"Pending"}
                FROM SupplyRequestItems AS i
                INNER JOIN MemberOrchards AS o ON
                    EXISTS (SELECT 1 FROM OutputCommitments AS c WHERE c.SupplyRequestItemId=i.Id AND c.MemberOrchardId=o.Id)
                    OR EXISTS (SELECT 1 FROM ContractAllocations AS a WHERE a.SupplyRequestItemId=i.Id AND a.MemberOrchardId=o.Id)
                    OR EXISTS (SELECT 1 FROM SupplementaryRequests AS s WHERE s.ContractItemId=i.ContractItemId AND s.MemberOrchardId=o.Id)
                INNER JOIN Users AS u ON u.Id=o.OwnerId
                WHERE i.OrchardSupplyRequestId={requestId} AND u.IsActive=1 AND u.IsDeleted=0 AND u.Role={"OrchardOwner"};
                """, ct);
        }
    }
}
