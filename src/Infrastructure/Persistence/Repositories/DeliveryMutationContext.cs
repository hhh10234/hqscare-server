using HQSCare.Application.Features.DeliveryLots;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class DeliveryMutationContext(ApplicationDbContext db) : IDeliveryMutationContext
{
    public Guid? LockedContractId { get; private set; }
    public void PinLockedContract(Guid contractId) => LockedContractId = contractId;

    public async Task<Result<Guid>> ResolveContractAsync(Guid orchardId, Guid supplyItemId, Guid actorId, CancellationToken ct)
    {
        if (!await db.MemberOrchards.AsNoTracking().AnyAsync(o => o.Id == orchardId && o.OwnerId == actorId, ct))
        {
            return Result.Failure<Guid>(MemberOrchardErrors.NotFound(orchardId));
        }
        var id = await db.SupplyRequestItems.AsNoTracking().Where(i => i.Id == supplyItemId)
            .Select(i => (Guid?)i.ContractItem!.OutputContractId).SingleOrDefaultAsync(ct);
        return id is null ? Result.Failure<Guid>(DeliveryLotErrors.NotFound(Guid.Empty)) : Result.Success(id.Value);
    }

    public async Task<Result<DeliverySourceContext>> LoadSourceAsync(Guid orchardId, Guid supplyItemId, Guid cropSeasonId,
        Guid zoneId, Guid? harvestId, Guid? supplementaryId, Guid actorId, Guid contractId, CancellationToken ct)
    {
        var parent = await ResolveContractAsync(orchardId, supplyItemId, actorId, ct);
        if (parent.IsFailure)
        {
            return Result.Failure<DeliverySourceContext>(parent.Error);
        }
        if (parent.Value != contractId)
        {
            return Result.Failure<DeliverySourceContext>(CommonErrors.ConcurrencyConflict);
        }
        var supply = await db.SupplyRequestItems.Include(i => i.ContractItem).ThenInclude(i => i!.OutputContract)
            .SingleOrDefaultAsync(i => i.Id == supplyItemId, ct);
        var zone = await db.Zones.SingleOrDefaultAsync(z => z.Id == zoneId && z.MemberOrchardId == orchardId, ct);
        var season = await db.CropSeasons.Include(s => s.Variety).SingleOrDefaultAsync(s => s.Id == cropSeasonId && s.ZoneId == zoneId, ct);
        var harvest = harvestId is null ? null : await db.HarvestRecords.SingleOrDefaultAsync(h => h.Id == harvestId && h.CropSeasonId == cropSeasonId && h.ZoneId == zoneId, ct);
        var supplementary = supplementaryId is null ? null : await db.SupplementaryRequests.SingleOrDefaultAsync(s =>
            s.Id == supplementaryId && s.MemberOrchardId == orchardId && s.ContractItemId == supply!.ContractItemId, ct);
        if (supply?.ContractItem?.OutputContract is null || zone is null || season?.Variety is null ||
            harvestId.HasValue && harvest is null || supplementaryId.HasValue && supplementary is null)
        {
            return Result.Failure<DeliverySourceContext>(DeliveryLotErrors.NotFound(Guid.Empty));
        }
        var allocation = await db.ContractAllocations.SingleOrDefaultAsync(a => a.MemberOrchardId == orchardId && a.SupplyRequestItemId == supplyItemId, ct);
        var delivered = supplementaryId is null ? 0m : await db.DeliveryLots.Where(l => l.SupplementaryRequestId == supplementaryId)
            .SumAsync(l => (decimal?)l.DeliveredQuantity, ct) ?? 0m;
        return Result.Success(new DeliverySourceContext(season, zone, supply.ContractItem.OutputContract, supply,
            supply.ContractItem, allocation, supplementary, harvest, delivered));
    }

    public async Task StageDeliveryRecipientsAsync(Guid deliveryId, Guid actorId, DateTimeOffset occurredAt, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Delivery notification snapshot requires a contract transaction.");
        }
        var eventId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Fe02NotificationJobs (EventId,EventKind,TargetId,OriginalActorId,OccurredAt,Status,LeaseGeneration)
            VALUES ({eventId},{"DeliveryRecorded"},{deliveryId},{actorId},{occurredAt},{"Pending"},{0L});
            INSERT INTO Fe02NotificationRecipients (EventId,RecipientId,Status)
            SELECT {eventId},Id,{"Pending"} FROM Users
            WHERE IsActive=1 AND IsDeleted=0 AND Role={"CooperativeRepresentative"};
            """, ct);
    }
}
