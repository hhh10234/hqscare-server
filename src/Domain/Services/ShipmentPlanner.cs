namespace HQSCare.Domain.Services;

// A lot that can still be shipped; WithinAllocation is what is left of the orchard's accepted allocation and accepted
// supplementary quantity for the contract item, Allocated the accepted allocation used to share the rest.
public sealed record ShippableLot(Guid LotId, string LotCode, Guid MemberOrchardId, DateOnly DeliveryDate, decimal Unshipped);

public sealed record OrchardShipmentQuota(decimal WithinAllocation, decimal Allocated);

// GBR-145 (AMENDMENT-v0.9 §2, D4): proposes how much of each lot of one contract item goes into the next shipment.
public static class ShipmentPlanner
{
    public static IReadOnlyDictionary<Guid, decimal> Propose(decimal remaining, IReadOnlyList<ShippableLot> lots,
        IReadOnlyDictionary<Guid, OrchardShipmentQuota> quotas)
    {
        var proposed = lots.ToDictionary(l => l.LotId, _ => 0m);
        if (remaining <= 0m)
        {
            return proposed;
        }
        var ordered = lots.OrderBy(l => l.DeliveryDate).ThenBy(l => l.LotCode, StringComparer.Ordinal).ToArray();

        // 1. Within the allocations, oldest delivery first.
        var within = quotas.ToDictionary(q => q.Key, q => q.Value.WithinAllocation);
        foreach (var lot in ordered)
        {
            var quota = within.GetValueOrDefault(lot.MemberOrchardId);
            var quantity = Math.Min(remaining, Math.Min(lot.Unshipped, quota));
            if (quantity <= 0m)
            {
                continue;
            }
            proposed[lot.LotId] = quantity;
            within[lot.MemberOrchardId] = quota - quantity;
            remaining -= quantity;
        }

        // 2. Above the allocations, shared in proportion to them. An orchard that runs out leaves its part to the others.
        var above = ordered.GroupBy(l => l.MemberOrchardId).ToDictionary(g => g.Key, g => g.Sum(l => l.Unshipped - proposed[l.LotId]));
        while (remaining > 0m)
        {
            var open = above.Where(a => a.Value > 0m).Select(a => a.Key).OrderBy(id => id).ToArray();
            if (open.Length == 0)
            {
                break;
            }
            var weights = open.ToDictionary(id => id, id => quotas.TryGetValue(id, out var q) ? q.Allocated : 0m);
            var total = weights.Values.Sum();
            var round = remaining;
            foreach (var id in open)
            {
                var share = total > 0m ? round * weights[id] / total : round / open.Length;
                share = Math.Min(Math.Min(decimal.Ceiling(share * 10_000m) / 10_000m, above[id]), remaining);
                Take(id, share);
                if (remaining <= 0m)
                {
                    break;
                }
            }
        }
        return proposed;

        void Take(Guid orchardId, decimal quantity)
        {
            above[orchardId] -= quantity;
            remaining -= quantity;
            foreach (var lot in ordered.Where(l => l.MemberOrchardId == orchardId))
            {
                var part = Math.Min(quantity, lot.Unshipped - proposed[lot.LotId]);
                proposed[lot.LotId] += part;
                quantity -= part;
            }
        }
    }
}
