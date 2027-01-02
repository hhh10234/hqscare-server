using HQSCare.Application.Features.DeliveryLots;
using HQSCare.Application.Features.HarvestRecords;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class InspectionMutationContext(ApplicationDbContext db, IHarvestUsageQueries harvestUsage) : IInspectionMutationContext
{
    public Task<Guid?> ResolveContractAsync(Guid deliveryId, CancellationToken ct) =>
        db.DeliveryLots.AsNoTracking().Where(l => l.Id == deliveryId).Select(l => (Guid?)l.SupplyRequestItem!.ContractItem!.OutputContractId).SingleOrDefaultAsync(ct);
    public Task<Guid?> ResolveCropSeasonAsync(Guid deliveryId, CancellationToken ct) =>
        db.DeliveryLots.AsNoTracking().Where(l => l.Id == deliveryId).Select(l => (Guid?)l.CropSeasonId).SingleOrDefaultAsync(ct);

    public Task<Guid?> GetOwnerAsync(Guid orchardId, CancellationToken ct) =>
        db.MemberOrchards.AsNoTracking().Where(o => o.Id == orchardId).Select(o => o.OwnerId).SingleOrDefaultAsync(ct);

    public async Task<decimal> GetShippedQuantityAsync(Guid deliveryId, CancellationToken ct) =>
        await db.BuyerShipmentLines.AsNoTracking().Where(l => l.DeliveryLotId == deliveryId).SumAsync(l => (decimal?)l.Quantity, ct) ?? 0m;

    public async Task<Result> CheckWeighingAgainstHarvestAsync(DeliveryLot lot, decimal previousQuantity, CancellationToken ct)
    {
        if (lot.HarvestRecordId is not { } harvestId || lot.ReceivedQuantity is not { } receivedQuantity || receivedQuantity <= previousQuantity)
        {
            return Result.Success();
        }
        var unitCode = await db.SupplyRequestItems.AsNoTracking().Where(i => i.Id == lot.SupplyRequestItemId).Select(i => i.ContractItem!.Unit!.Code).SingleAsync(ct);
        if (HarvestMassUnit.GetConversionFactor(unitCode) is null)
        {
            return Result.Success();
        }
        // Like a new lot: writing the crop season makes a second lot or weighing on the same harvest wait and see this one.
        var season = await db.CropSeasons.SingleAsync(s => s.Id == lot.CropSeasonId, ct);
        db.Entry(season).Property(s => s.Status).IsModified = true;
        var total = await db.HarvestRecords.AsNoTracking().Where(h => h.Id == harvestId).Select(h => h.TotalHarvestedQuantity).SingleAsync(ct);
        return DeliveryLot.CheckHarvestRemaining(total, unitCode, receivedQuantity, await harvestUsage.GetUsedKgAsync(harvestId, lot.Id, ct));
    }
}
