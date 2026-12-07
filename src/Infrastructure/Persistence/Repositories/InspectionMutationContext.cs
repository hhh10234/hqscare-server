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
}
