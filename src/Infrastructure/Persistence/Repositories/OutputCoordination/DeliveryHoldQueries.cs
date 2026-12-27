using HQSCare.Application.Features.DeliveryLots;
using HQSCare.Application.Features.DeliveryLots.Contracts;
using HQSCare.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class DeliveryHoldQueries(ApplicationDbContext db) : IDeliveryHoldQueries
{
    public async Task<IReadOnlyList<DeliveryHoldResponse>?> GetAsync(Guid seasonId, Guid actorId, bool cooperative, CancellationToken ct) =>
        await db.CropSeasons.AsNoTracking()
            .Where(s => s.Id == seasonId && (cooperative || s.Zone!.MemberOrchard!.OwnerId == actorId))
            .Select(s => db.Set<DeliveryHold>().Where(h => h.CropSeasonId == s.Id)
                .OrderByDescending(h => h.HeldAt).ThenBy(h => h.Id)
                .Select(h => new DeliveryHoldResponse(h.RequestId, h.Reason, h.HeldAt, h.ReleasedAt,
                    cooperative && h.AssignedVerifierId == actorId && !h.ReleasedAt.HasValue))
                .ToList())
            .SingleOrDefaultAsync(ct);
}
