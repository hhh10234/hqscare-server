using HQSCare.Application.Features.SupplyCapacity;
using HQSCare.Application.Features.SupplyCapacity.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

// UC-100: raw facts for the supply capacity; care, cost and revenue data are never read here (GBR-04).
internal sealed class SupplyCapacityQueries(ApplicationDbContext db) : ISupplyCapacityQueries
{
    public async Task<SupplyCapacityFacts> GetFactsAsync(Guid fruitTypeId, Guid? varietyId, Guid orchardId, CancellationToken ct)
    {
        var seasons = await db.CropSeasons.AsNoTracking()
            .Where(s => s.Status == CropSeasonStatus.Active && s.ExpectedYieldKg != null && s.Variety!.FruitTypeId == fruitTypeId &&
                (varietyId == null || s.VarietyId == varietyId) && s.Zone!.MemberOrchardId == orchardId)
            .Select(s => new { s.Id, Yield = s.ExpectedYieldKg!.Value }).ToListAsync(ct);
        var seasonIds = seasons.Select(s => s.Id).ToArray();
        var deliveries = await db.DeliveryLots.AsNoTracking()
            .Where(l => seasonIds.Contains(l.CropSeasonId) && l.Status != DeliveryLotStatus.Cancelled)
            .Select(l => new { l.DeliveredQuantity, UnitCode = l.SupplyRequestItem!.ContractItem!.Unit!.Code }).ToListAsync(ct);
        var commitments = await db.OutputCommitments.AsNoTracking()
            .Where(c => c.DeletedAt == null && c.MemberOrchardId == orchardId &&
                c.SupplyRequestItem!.ContractItem!.OutputContract!.Status == OutputContractStatus.Open &&
                c.SupplyRequestItem.ContractItem.FruitTypeId == fruitTypeId &&
                (varietyId == null || c.SupplyRequestItem.ContractItem.VarietyId == varietyId))
            .Select(c => new { c.Id, c.CommittedQuantity, UnitCode = c.SupplyRequestItem!.ContractItem!.Unit!.Code,
                Delivered = db.DeliveryLots.Where(l => l.MemberOrchardId == c.MemberOrchardId && l.SupplyRequestItemId == c.SupplyRequestItemId &&
                    l.SupplementaryRequestId == null && l.Status != DeliveryLotStatus.Cancelled).Sum(l => (decimal?)l.DeliveredQuantity) ?? 0m })
            .ToListAsync(ct);
        return new SupplyCapacityFacts(seasons.Select(s => new CapacitySeason(orchardId, s.Yield)).ToArray(),
            commitments.Select(c => new CapacityCommitment(c.Id, ToKg(Math.Max(0m, c.CommittedQuantity - c.Delivered), c.UnitCode))).ToArray(),
            deliveries.Select(d => new CapacityDelivery(ToKg(d.DeliveredQuantity, d.UnitCode))).ToArray());
    }

    public async Task<SupplyOutlookFacts> GetOutlookFactsAsync(Guid fruitTypeId, Guid? varietyId, CancellationToken ct)
    {
        var seasons = await db.CropSeasons.AsNoTracking()
            .Where(s => s.Status == CropSeasonStatus.Active && s.Variety!.FruitTypeId == fruitTypeId && (varietyId == null || s.VarietyId == varietyId) &&
                s.Zone!.MemberOrchard!.Status == OrchardStatus.Active)
            .Select(s => new { OrchardId = s.Zone!.MemberOrchardId, s.Zone.MemberOrchard!.OrchardName, s.ExpectedYieldKg, s.ExpectedHarvestFrom, s.ExpectedHarvestTo,
                Harvested = db.HarvestRecords.Where(h => h.CropSeasonId == s.Id)
                    .Sum(h => (decimal?)(h.TotalHarvestedQuantity - (h.EstimatedDiscardedQuantity ?? 0m))) ?? 0m })
            .ToListAsync(ct);
        return new SupplyOutlookFacts(
            seasons.Where(s => s.ExpectedYieldKg != null).Select(s => new CapacityEstimate(s.OrchardId, s.OrchardName, s.ExpectedYieldKg!.Value, s.Harvested,
                s.ExpectedHarvestFrom!.Value, s.ExpectedHarvestTo!.Value)).ToArray(),
            await PromisesAsync(fruitTypeId, varietyId, ct), await QuotasAsync(fruitTypeId, varietyId, ct),
            seasons.Where(s => s.ExpectedYieldKg == null).Select(s => new OrchardWithoutEstimate(s.OrchardId, s.OrchardName)).Distinct().ToArray());
    }

    private async Task<IReadOnlyList<CapacityPromise>> PromisesAsync(Guid fruitTypeId, Guid? varietyId, CancellationToken ct)
    {
        var items = await db.ContractItems.AsNoTracking()
            .Where(i => i.OutputContract!.Status == OutputContractStatus.Open && i.FruitTypeId == fruitTypeId &&
                (varietyId == null || i.VarietyId == null || i.VarietyId == varietyId))
            .Select(i => new { i.RequiredQuantity, i.QuantityDeliveredToBuyer, i.DeliveryDeadline, UnitCode = i.Unit!.Code,
                Tranches = i.DeliveryTranches.OrderBy(t => t.Sequence).Select(t => new { t.Deadline, t.Quantity }).ToList(),
                // Everything that reached the cooperative and was not turned away, less what left again on a shipment.
                Received = db.DeliveryLots.Where(l => l.SupplyRequestItem!.ContractItemId == i.Id && l.Status != DeliveryLotStatus.Cancelled)
                    .Sum(l => (decimal?)(l.Status == DeliveryLotStatus.Inspected ? l.AcceptedQuantity ?? 0m
                        : l.Status == DeliveryLotStatus.Received ? l.ReceivedQuantity ?? l.DeliveredQuantity : l.DeliveredQuantity)) ?? 0m,
                Shipped = db.BuyerShipmentLines.Where(l => l.DeliveryLot!.SupplyRequestItem!.ContractItemId == i.Id).Sum(l => (decimal?)l.Quantity) ?? 0m })
            .ToListAsync(ct);
        return items.SelectMany(i => SupplyCapacityCalculator.Promises(i.RequiredQuantity, i.QuantityDeliveredToBuyer + Math.Max(0m, i.Received - i.Shipped),
            i.DeliveryDeadline, i.Tranches.Select(t => (t.Deadline, t.Quantity)).ToArray(), HarvestMassUnit.GetConversionFactor(i.UnitCode))).ToArray();
    }

    // What each orchard accepted to deliver and has not delivered yet.
    private async Task<IReadOnlyList<CapacityQuota>> QuotasAsync(Guid fruitTypeId, Guid? varietyId, CancellationToken ct)
    {
        var allocations = await db.ContractAllocations.AsNoTracking()
            .Where(a => a.AcceptedQuantity > 0m && a.SupplyRequestItem!.ContractItem!.OutputContract!.Status == OutputContractStatus.Open &&
                a.SupplyRequestItem.ContractItem.FruitTypeId == fruitTypeId &&
                (varietyId == null || a.SupplyRequestItem.ContractItem.VarietyId == null || a.SupplyRequestItem.ContractItem.VarietyId == varietyId))
            .Select(a => new { a.MemberOrchardId, Quantity = a.AcceptedQuantity, UnitCode = a.SupplyRequestItem!.ContractItem!.Unit!.Code,
                Delivered = db.DeliveryLots.Where(l => l.MemberOrchardId == a.MemberOrchardId && l.SupplyRequestItemId == a.SupplyRequestItemId &&
                    l.SupplementaryRequestId == null && l.Status != DeliveryLotStatus.Cancelled).Sum(l => (decimal?)l.DeliveredQuantity) ?? 0m })
            .ToListAsync(ct);
        var supplementary = await db.SupplementaryRequests.AsNoTracking()
            .Where(r => r.Status == SupplementaryRequestStatus.Open && r.ResponseStatus == OfferResponseStatus.Accepted &&
                r.ContractItem!.OutputContract!.Status == OutputContractStatus.Open && r.ContractItem.FruitTypeId == fruitTypeId &&
                (varietyId == null || r.ContractItem.VarietyId == null || r.ContractItem.VarietyId == varietyId))
            .Select(r => new { r.MemberOrchardId, Quantity = r.AdditionalQuantity, UnitCode = r.ContractItem!.Unit!.Code,
                Delivered = db.DeliveryLots.Where(l => l.SupplementaryRequestId == r.Id && l.Status != DeliveryLotStatus.Cancelled)
                    .Sum(l => (decimal?)l.DeliveredQuantity) ?? 0m })
            .ToListAsync(ct);
        return allocations.Concat(supplementary)
            .Select(q => new CapacityQuota(q.MemberOrchardId, ToKg(Math.Max(0m, q.Quantity - q.Delivered), q.UnitCode))).ToArray();
    }

    private static decimal? ToKg(decimal quantity, string unitCode) => quantity * HarvestMassUnit.GetConversionFactor(unitCode);
}
