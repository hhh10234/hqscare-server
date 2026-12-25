using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

// What one orchard may count on for one contract item: Total = accepted allocation + accepted supplementary quantity (D4).
internal sealed record OrchardQuota(decimal Allocated, decimal Total);

internal static class OrchardQuotas
{
    public static async Task<IReadOnlyDictionary<(Guid ContractItemId, Guid OrchardId), OrchardQuota>> LoadAsync(ApplicationDbContext db, Guid contractId,
        CancellationToken ct)
    {
        var allocated = await db.ContractAllocations.AsNoTracking().Where(a => a.SupplyRequestItem!.ContractItem!.OutputContractId == contractId)
            .GroupBy(a => new { a.SupplyRequestItem!.ContractItemId, a.MemberOrchardId })
            .Select(g => new { g.Key.ContractItemId, g.Key.MemberOrchardId, Quantity = g.Sum(a => a.AcceptedQuantity) }).ToListAsync(ct);
        var supplementary = await db.SupplementaryRequests.AsNoTracking()
            .Where(s => s.ContractItem!.OutputContractId == contractId && s.ResponseStatus == OfferResponseStatus.Accepted)
            .GroupBy(s => new { s.ContractItemId, s.MemberOrchardId })
            .Select(g => new { g.Key.ContractItemId, g.Key.MemberOrchardId, Quantity = g.Sum(s => s.AdditionalQuantity) }).ToListAsync(ct);
        return allocated.Select(a => (a.ContractItemId, a.MemberOrchardId)).Union(supplementary.Select(s => (s.ContractItemId, s.MemberOrchardId)))
            .ToDictionary(key => key, key =>
            {
                var own = allocated.SingleOrDefault(a => a.ContractItemId == key.ContractItemId && a.MemberOrchardId == key.MemberOrchardId)?.Quantity ?? 0m;
                var extra = supplementary.SingleOrDefault(s => s.ContractItemId == key.ContractItemId && s.MemberOrchardId == key.MemberOrchardId)?.Quantity ?? 0m;
                return new OrchardQuota(own, own + extra);
            });
    }
}
