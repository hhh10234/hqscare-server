using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

/// <summary>Resolves the first successfully configured boundary without using registration or name order.</summary>
internal static class LegacyOwnerOrchard
{
    internal static async Task<Guid?> ResolveIdAsync(
        ApplicationDbContext context, Guid ownerId, CancellationToken ct)
    {
        var owned = context.MemberOrchards.AsNoTracking().Where(o => o.OwnerId == ownerId);
        var ids = await owned.Select(o => o.Id).Take(2).ToListAsync(ct);
        if (ids.Count < 2)
        {
            return ids.Count == 1 ? ids[0] : null;
        }

        var firstSaves = context.ChangeHistories.AsNoTracking().Where(h =>
            h.EntityType == "MemberOrchard" && h.Action == "Update" &&
            h.ChangedFields == "Boundary" && h.OldValues == null && h.NewValues != null &&
            owned.Any(o => o.Id == h.EntityId));

        // Missing historical evidence must not silently move an existing legacy workspace.
        if (await owned.AnyAsync(o => o.Boundary != null &&
            !firstSaves.Any(h => h.EntityId == o.Id), ct))
        {
            return null;
        }

        var candidates = await firstSaves
            .Where(h => !firstSaves.Any(earlier => earlier.ChangedAt < h.ChangedAt))
            .Select(h => h.EntityId).Distinct().Take(2).ToListAsync(ct);
        return candidates.Count == 1 ? candidates[0] : null;
    }
}
