using HQSCare.Application.Features.DeliveryLots;
using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class DeliveryMutationContext(ApplicationDbContext db, IHarvestUsageQueries harvestUsage) : IDeliveryMutationContext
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
        if (supply?.ContractItem?.OutputContract is null || zone is null || season?.Variety is null
            || season.Status == CropSeasonStatus.Cancelled
            || (harvestId.HasValue && harvest is null)
            || (supplementaryId.HasValue && supplementary is null))
        {
            return Result.Failure<DeliverySourceContext>(DeliveryLotErrors.NotFound(Guid.Empty));
        }
        var allocation = await db.ContractAllocations.SingleOrDefaultAsync(a => a.MemberOrchardId == orchardId && a.SupplyRequestItemId == supplyItemId, ct);
        var delivered = supplementaryId is null ? 0m : await SupplementaryDeliveredAsync(supplementaryId.Value, null, ct);
        var orchardDelivered = await OrchardDeliveredAsync(orchardId, supplyItemId, null, ct);
        db.Entry(season).Property(value => value.Status).IsModified = true;
        var awaiting = await AwaitingReconfirmationAsync(orchardId, supplyItemId, ct);
        var unitCode = await UnitCodeAsync(supply.ContractItem.UnitId, ct);
        var used = harvest is null ? 0m : await harvestUsage.GetUsedKgAsync(harvest.Id, null, ct);
        return Result.Success(new DeliverySourceContext(season, zone, supply.ContractItem.OutputContract, supply,
            supply.ContractItem, allocation, supplementary, harvest, delivered, orchardDelivered, awaiting, unitCode, used));
    }

    public async Task<Result<DeliveryLotEditContext>> LoadLotAsync(Guid deliveryLotId, Guid actorId, CancellationToken ct)
    {
        var lot = await db.DeliveryLots.Include(l => l.SupplyRequestItem).ThenInclude(i => i!.ContractItem).ThenInclude(i => i!.OutputContract)
            .SingleOrDefaultAsync(l => l.Id == deliveryLotId && l.MemberOrchard!.OwnerId == actorId, ct);
        if (lot?.SupplyRequestItem?.ContractItem?.OutputContract is not { } contract)
        {
            return Result.Failure<DeliveryLotEditContext>(DeliveryLotErrors.NotFound(deliveryLotId));
        }
        if (await SeasonOperations.HasTraceAsync(db, deliveryLotId, lot.CropSeasonId, ct))
        {
            return Result.Failure<DeliveryLotEditContext>(DeliveryLotErrors.NotEditable);
        }
        var allocation = await db.ContractAllocations.SingleOrDefaultAsync(a => a.MemberOrchardId == lot.MemberOrchardId &&
            a.SupplyRequestItemId == lot.SupplyRequestItemId, ct);
        var supplementary = lot.SupplementaryRequestId is null ? null
            : await db.SupplementaryRequests.SingleOrDefaultAsync(s => s.Id == lot.SupplementaryRequestId, ct);
        var supplementaryDelivered = supplementary is null ? 0m : await SupplementaryDeliveredAsync(supplementary.Id, lot.Id, ct);
        var orchardDelivered = await OrchardDeliveredAsync(lot.MemberOrchardId, lot.SupplyRequestItemId, lot.Id, ct);
        var awaiting = await AwaitingReconfirmationAsync(lot.MemberOrchardId, lot.SupplyRequestItemId, ct);
        var unitCode = await UnitCodeAsync(lot.SupplyRequestItem!.ContractItem!.UnitId, ct);
        var harvestTotal = lot.HarvestRecordId is null ? null : await db.HarvestRecords.AsNoTracking().Where(h => h.Id == lot.HarvestRecordId)
            .Select(h => (decimal?)h.TotalHarvestedQuantity).SingleOrDefaultAsync(ct);
        var used = lot.HarvestRecordId is null ? 0m : await harvestUsage.GetUsedKgAsync(lot.HarvestRecordId.Value, lot.Id, ct);
        return Result.Success(new DeliveryLotEditContext(lot, contract, allocation, supplementary, supplementaryDelivered, orchardDelivered,
            awaiting, unitCode, harvestTotal, used));
    }

    private Task<bool> AwaitingReconfirmationAsync(Guid orchardId, Guid supplyItemId, CancellationToken ct) =>
        db.OutputCommitments.AsNoTracking().AnyAsync(c => c.MemberOrchardId == orchardId && c.SupplyRequestItemId == supplyItemId &&
            c.DeletedAt == null && c.AcceptedTermsVersion < c.SupplyRequestItem!.TermsVersion, ct);

    private Task<string> UnitCodeAsync(Guid unitId, CancellationToken ct) =>
        db.Units.AsNoTracking().Where(u => u.Id == unitId).Select(u => u.Code).SingleAsync(ct);

    public Task StageDeliveryChangedRecipientsAsync(Guid deliveryId, Guid actorId, DateTimeOffset occurredAt, string message, CancellationToken ct) =>
        StageRepresentativesAsync("DeliveryChanged", deliveryId, actorId, occurredAt, message, ct);

    // Rejected quantities do not reopen a supplementary quota; cancelled lots release it (GBR-125).
    private async Task<decimal> SupplementaryDeliveredAsync(Guid supplementaryId, Guid? excludedLotId, CancellationToken ct) =>
        await db.DeliveryLots.Where(l => l.SupplementaryRequestId == supplementaryId && l.Status != DeliveryLotStatus.Cancelled &&
            (excludedLotId == null || l.Id != excludedLotId)).SumAsync(l => (decimal?)l.DeliveredQuantity, ct) ?? 0m;

    // H2 + AMENDMENT-v0.7: ordinary lots of the orchard for the item — declared, weighed or accepted quantity by status.
    private async Task<decimal> OrchardDeliveredAsync(Guid orchardId, Guid supplyItemId, Guid? excludedLotId, CancellationToken ct) =>
        await db.DeliveryLots.Where(l => l.MemberOrchardId == orchardId && l.SupplyRequestItemId == supplyItemId &&
                l.SupplementaryRequestId == null && l.Status != DeliveryLotStatus.Cancelled && (excludedLotId == null || l.Id != excludedLotId))
            .SumAsync(l => (decimal?)(l.Status == DeliveryLotStatus.Inspected ? l.AcceptedQuantity ?? 0m
                : l.Status == DeliveryLotStatus.Received ? l.ReceivedQuantity ?? l.DeliveredQuantity : l.DeliveredQuantity), ct) ?? 0m;

    public Task StageDeliveryRecipientsAsync(Guid deliveryId, Guid actorId, DateTimeOffset occurredAt, CancellationToken ct) =>
        StageRepresentativesAsync("DeliveryRecorded", deliveryId, actorId, occurredAt, null, ct);

    private async Task StageRepresentativesAsync(string eventKind, Guid deliveryId, Guid actorId, DateTimeOffset occurredAt, string? detail,
        CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Delivery notification snapshot requires a contract transaction.");
        }
        var eventId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO Fe02NotificationJobs (EventId,EventKind,TargetId,OriginalActorId,OccurredAt,Detail,Status,LeaseGeneration)
            VALUES ({eventId},{eventKind},{deliveryId},{actorId},{occurredAt},{detail},{"Pending"},{0L});
            INSERT INTO Fe02NotificationRecipients (EventId,RecipientId,Status)
            SELECT {eventId},Id,{"Pending"} FROM Users
            WHERE IsActive=1 AND IsDeleted=0 AND Role={"CooperativeRepresentative"};
            """, ct);
    }
}
