using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Domain.Enums;
using HQSCare.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class HarvestUsageQueries(ApplicationDbContext db) : IHarvestUsageQueries
{
    public async Task<decimal> GetUsedKgAsync(Guid harvestRecordId, Guid? excludingLotId, CancellationToken ct) =>
        await Usage().Where(u => u.HarvestRecordId == harvestRecordId && (excludingLotId == null || u.LotId != excludingLotId))
            .SumAsync(u => (decimal?)u.Kg, ct) ?? 0m;

    public async Task<IReadOnlyDictionary<Guid, decimal>> GetUsedKgAsync(IReadOnlyCollection<Guid> harvestRecordIds, CancellationToken ct)
    {
        if (harvestRecordIds.Count == 0)
        {
            return new Dictionary<Guid, decimal>();
        }
        var rows = await Usage().Where(u => harvestRecordIds.Contains(u.HarvestRecordId)).GroupBy(u => u.HarvestRecordId)
            .Select(g => new { g.Key, Kg = g.Sum(u => u.Kg) }).ToListAsync(ct);
        return rows.ToDictionary(r => r.Key, r => r.Kg);
    }

    // F1: lots are converted through the item's mass unit; lots of items in other units are left out.
    private IQueryable<HarvestUsageRow> Usage() =>
        from lot in db.DeliveryLots.AsNoTracking()
        where lot.HarvestRecordId != null && lot.Status != DeliveryLotStatus.Cancelled
        join item in db.SupplyRequestItems on lot.SupplyRequestItemId equals item.Id
        join contractItem in db.ContractItems on item.ContractItemId equals contractItem.Id
        join unit in db.Units on contractItem.UnitId equals unit.Id
        where unit.Code == HarvestMassUnit.KgCode || unit.Code == HarvestMassUnit.TaCode || unit.Code == HarvestMassUnit.TanCode
        select new HarvestUsageRow
        {
            LotId = lot.Id,
            HarvestRecordId = lot.HarvestRecordId!.Value,
            // GBR-133: the weighed quantity once the cooperative has weighed the lot, the declared quantity before.
            Kg = (lot.ReceivedQuantity ?? lot.DeliveredQuantity) * (unit.Code == HarvestMassUnit.TanCode ? HarvestMassUnit.TanConversionFactor
                : unit.Code == HarvestMassUnit.TaCode ? HarvestMassUnit.TaConversionFactor : HarvestMassUnit.KgConversionFactor)
        };

    private sealed class HarvestUsageRow
    {
        public Guid LotId { get; init; }
        public Guid HarvestRecordId { get; init; }
        public decimal Kg { get; init; }
    }
}
