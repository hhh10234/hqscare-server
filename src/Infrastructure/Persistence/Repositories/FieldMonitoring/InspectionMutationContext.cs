using HQSCare.Application.Features.DeliveryLots;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class InspectionMutationContext(ApplicationDbContext db) : IInspectionMutationContext
{
    public Task<Guid?> ResolveContractAsync(Guid deliveryId, CancellationToken ct) =>
        db.DeliveryLots.AsNoTracking().Where(l => l.Id == deliveryId).Select(l => (Guid?)l.SupplyRequestItem!.ContractItem!.OutputContractId).SingleOrDefaultAsync(ct);
    public Task<Guid?> ResolveCropSeasonAsync(Guid deliveryId, CancellationToken ct) =>
        db.DeliveryLots.AsNoTracking().Where(l => l.Id == deliveryId).Select(l => (Guid?)l.CropSeasonId).SingleOrDefaultAsync(ct);

    public Task<Guid?> GetOwnerAsync(Guid orchardId, CancellationToken ct) =>
        db.MemberOrchards.AsNoTracking().Where(o => o.Id == orchardId).Select(o => o.OwnerId).SingleOrDefaultAsync(ct);

    public async Task<decimal> GetShippedQuantityAsync(Guid deliveryId, CancellationToken ct) =>
        await db.BuyerShipmentLines.AsNoTracking().Where(l => l.DeliveryLotId == deliveryId).SumAsync(l => (decimal?)l.Quantity, ct) ?? 0m;
}
