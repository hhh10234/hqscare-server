using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.OutputContracts;
using HQSCare.Application.Features.OutputContracts.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class ContractAmendmentStore(ApplicationDbContext db) : IContractAmendmentStore, IContractAmendmentQueries
{
    public async Task<IReadOnlyDictionary<Guid, ContractItemUsage>> GetItemUsageAsync(Guid contractId, CancellationToken ct)
    {
        var items = await db.ContractItems.AsNoTracking().Where(i => i.OutputContractId == contractId)
            .Select(i => new
            {
                i.Id,
                InUse = i.SupplyRequestItems.Any() || i.SupplementaryRequests.Any(),
                LatestDeadline = i.SupplyRequestItems.Max(s => (DateOnly?)s.DeliveryDeadline)
            }).ToListAsync(ct);
        // MSG-96: accepted quantity of inspected lots; cancelled and pending lots are not accepted yet.
        var accepted = await db.DeliveryLots.AsNoTracking()
            .Where(l => l.SupplyRequestItem!.ContractItem!.OutputContractId == contractId && l.Status == DeliveryLotStatus.Inspected)
            .GroupBy(l => l.SupplyRequestItem!.ContractItemId)
            .Select(g => new { ContractItemId = g.Key, Accepted = g.Sum(l => l.AcceptedQuantity ?? 0m) }).ToListAsync(ct);
        return items.ToDictionary(i => i.Id, i => new ContractItemUsage(i.InUse,
            accepted.SingleOrDefault(a => a.ContractItemId == i.Id)?.Accepted ?? 0m, i.LatestDeadline));
    }

    public async Task AddAsync(ContractAmendment amendment, CancellationToken ct) => await db.ContractAmendments.AddAsync(amendment, ct);

    public async Task<IReadOnlyList<string>> GetVisibleRequestCodesAsync(IReadOnlyList<Guid> contractItemIds, CancellationToken ct) =>
        await db.SupplyRequestItems.AsNoTracking()
            .Where(s => contractItemIds.Contains(s.ContractItemId) && (s.OrchardSupplyRequest!.Status == SupplyRequestStatus.Published ||
                s.OrchardSupplyRequest.Status == SupplyRequestStatus.Closed))
            .Select(s => s.OrchardSupplyRequest!.RequestCode).Distinct().OrderBy(c => c).ToListAsync(ct);

    public async Task StageAmendedRecipientsAsync(Guid contractId, IReadOnlyList<Guid> contractItemIds, Guid actorId,
        DateTimeOffset occurredAt, string message, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A contract transaction is required for recipient snapshots.");
        }
        var supplyItems = await db.SupplyRequestItems.AsNoTracking().Where(s => contractItemIds.Contains(s.ContractItemId))
            .Select(s => s.Id).ToListAsync(ct);
        var owners = await db.MemberOrchards.AsNoTracking().Where(o => o.OwnerId != null &&
                (db.OutputCommitments.Any(c => c.MemberOrchardId == o.Id && c.DeletedAt == null && supplyItems.Contains(c.SupplyRequestItemId)) ||
                 db.ContractAllocations.Any(a => a.MemberOrchardId == o.Id && a.AllocatedQuantity > 0m && supplyItems.Contains(a.SupplyRequestItemId))))
            .Select(o => o.OwnerId!.Value).Distinct().ToListAsync(ct);
        var recipients = await db.Users.AsNoTracking().Where(u => owners.Contains(u.Id) && u.IsActive && u.Role == "OrchardOwner")
            .OrderBy(u => u.Id).Select(u => u.Id).ToListAsync(ct);
        if (recipients.Count == 0)
        {
            return;
        }
        var eventId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Fe02NotificationJobs (EventId,EventKind,TargetId,OriginalActorId,OccurredAt,Detail,Status,LeaseGeneration)
            VALUES ({eventId},{"OutputContractAmended"},{contractId},{actorId},{occurredAt},{message},{"Pending"},{0L});
            """, ct);
        foreach (var recipient in recipients)
        {
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"INSERT INTO Fe02NotificationRecipients (EventId,RecipientId,Status) VALUES ({eventId},{recipient},{"Pending"});", ct);
        }
    }

    public Task<bool> ContractExistsAsync(Guid contractId, CancellationToken ct) =>
        db.OutputContracts.AsNoTracking().AnyAsync(c => c.Id == contractId, ct);

    public async Task<PaginatedList<ContractAmendmentDto>> GetPagedAsync(Guid contractId, int pageNumber, int pageSize, CancellationToken ct)
    {
        var scope = db.ContractAmendments.AsNoTracking().Where(a => a.OutputContractId == contractId);
        var count = await scope.CountAsync(ct);
        var rows = await scope.OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.Id)
            .Skip((pageNumber - 1) * pageSize).Take(pageSize)
            .Select(a => new ContractAmendmentDto(a.Id, a.ActorId, db.Users.IgnoreQueryFilters().Where(u => u.Id == a.ActorId).Select(u => u.FullName).FirstOrDefault(),
                a.OccurredAt, a.Reason, a.PreviousValues, a.NewValues, a.AppendixAttachmentId))
            .ToListAsync(ct);
        return new PaginatedList<ContractAmendmentDto>(rows, count, pageNumber, pageSize);
    }
}
