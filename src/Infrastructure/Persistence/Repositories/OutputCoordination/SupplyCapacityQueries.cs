using HQSCare.Application.Features.SupplyCapacity;
using HQSCare.Domain.Enums;
using HQSCare.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

// AMENDMENT-v0.9 §6 (UC-100): raw facts for the supply capacity; care, cost and revenue data are never read here (GBR-04).
internal sealed class SupplyCapacityQueries(ApplicationDbContext db) : ISupplyCapacityQueries
{
    public async Task<SupplyCapacityFacts> GetFactsAsync(Guid fruitTypeId, Guid? varietyId, Guid? orchardId, CancellationToken ct)
    {
        var seasons = await db.CropSeasons.AsNoTracking()
            .Where(s => s.Status == CropSeasonStatus.Active && s.ExpectedYieldKg != null && s.Variety!.FruitTypeId == fruitTypeId &&
                (varietyId == null || s.VarietyId == varietyId) && (orchardId == null || s.Zone!.MemberOrchardId == orchardId))
            .Select(s => new { s.Id, OrchardId = s.Zone!.MemberOrchardId, Yield = s.ExpectedYieldKg!.Value, From = s.ExpectedHarvestFrom!.Value,
                To = s.ExpectedHarvestTo!.Value }).ToListAsync(ct);
        var seasonIds = seasons.Select(s => s.Id).ToArray();
        var deliveries = await db.DeliveryLots.AsNoTracking()
            .Where(l => seasonIds.Contains(l.CropSeasonId) && l.Status != DeliveryLotStatus.Cancelled)
            .Select(l => new { l.MemberOrchardId, l.DeliveryDate, l.DeliveredQuantity, UnitCode = l.SupplyRequestItem!.ContractItem!.Unit!.Code })
            .ToListAsync(ct);
        var commitments = await db.OutputCommitments.AsNoTracking()
            .Where(c => c.DeletedAt == null && c.SupplyRequestItem!.ContractItem!.OutputContract!.Status == OutputContractStatus.Open &&
                c.SupplyRequestItem.ContractItem.FruitTypeId == fruitTypeId &&
                (varietyId == null || c.SupplyRequestItem.ContractItem.VarietyId == varietyId) && (orchardId == null || c.MemberOrchardId == orchardId))
            .Select(c => new { c.Id, c.MemberOrchardId, c.CommittedQuantity, c.SupplyRequestItem!.DeliveryDeadline,
                UnitCode = c.SupplyRequestItem.ContractItem!.Unit!.Code,
                Delivered = db.DeliveryLots.Where(l => l.MemberOrchardId == c.MemberOrchardId && l.SupplyRequestItemId == c.SupplyRequestItemId &&
                    l.SupplementaryRequestId == null && l.Status != DeliveryLotStatus.Cancelled).Sum(l => (decimal?)l.DeliveredQuantity) ?? 0m })
            .ToListAsync(ct);
        var orchardIds = seasons.Select(s => s.OrchardId).Concat(commitments.Select(c => c.MemberOrchardId)).Distinct().ToArray();
        var names = await db.MemberOrchards.AsNoTracking().Where(o => orchardIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.OrchardName, ct);
        return new SupplyCapacityFacts(names,
            seasons.Select(s => new CapacitySeason(s.OrchardId, s.Yield, s.From, s.To)).ToArray(),
            commitments.Select(c => new CapacityCommitment(c.MemberOrchardId, c.Id, c.DeliveryDeadline,
                ToKg(Math.Max(0m, c.CommittedQuantity - c.Delivered), c.UnitCode))).ToArray(),
            deliveries.Select(d => new CapacityDelivery(d.MemberOrchardId, d.DeliveryDate, ToKg(d.DeliveredQuantity, d.UnitCode))).ToArray());
    }

    private static decimal? ToKg(decimal quantity, string unitCode) => quantity * HarvestMassUnit.GetConversionFactor(unitCode);
}
