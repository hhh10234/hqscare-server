using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class DeliveryHoldRepository(ApplicationDbContext db) : IDeliveryHoldRepository
{
    public Task<DeliveryHold?> FindAsync(Guid cropSeasonId, Guid requestId, CancellationToken ct) =>
        db.Set<DeliveryHold>().SingleOrDefaultAsync(h => h.CropSeasonId == cropSeasonId && h.RequestId == requestId, ct);

    public void Add(DeliveryHold hold) => db.Set<DeliveryHold>().Add(hold);
}
