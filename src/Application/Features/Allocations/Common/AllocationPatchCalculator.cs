namespace HQSCare.Application.Features.Allocations.Common;

public sealed record AllocationPair(Guid SupplyRequestItemId, Guid MemberOrchardId, decimal Quantity);
public sealed record AllocationItemTarget(Guid ContractItemId, decimal RequiredQuantity, decimal TolerancePercent = 0m)
{
    // GBR-147: the buyer takes this much without a confirmation; the cooperative still pays for what it allocated above it (GBR-146).
    public decimal MaximumQuantity => RequiredQuantity * (100m + TolerancePercent) / 100m;
}
public sealed record AllocationSupplyItem(Guid SupplyRequestItemId, Guid ContractItemId);
public sealed record AllocationWarning(string Code, Guid ContractItemId, Guid? SupplyRequestItemId, Guid? MemberOrchardId);
public sealed record AllocationPatchResult(IReadOnlyList<AllocationPair> FinalPairs, IReadOnlyList<AllocationPair> ChangedPairs,
    IReadOnlyList<AllocationWarning> Warnings);

public static class AllocationPatchCalculator
{
    public const string TermsNotReconfirmed = "ContractAllocation.TermsNotReconfirmed";
    public const string AboveTarget = "ContractAllocation.AboveTarget";

    // awaitingReconfirmation: (supply item, orchard) pairs whose active commitment still holds older terms (GBR-132). Allocating to them
    // only warns (TermsNotReconfirmed, no confirmation flag); delivery is blocked until the orchard reconfirms (AMENDMENT-v0.6 §3).
    public static AllocationPatchResult Calculate(IReadOnlyList<AllocationPair> current, IReadOnlyList<AllocationPair> patch,
        IReadOnlyList<AllocationPair> activeCommitments, IReadOnlyList<AllocationSupplyItem> supplyItems,
        IReadOnlyList<AllocationItemTarget> targets, IReadOnlyCollection<AllocationPair>? awaitingReconfirmation = null)
    {
        var final = current.ToDictionary(p => (p.SupplyRequestItemId, p.MemberOrchardId));
        var changes = new List<AllocationPair>();
        foreach (var pair in patch)
        {
            if (!final.TryGetValue((pair.SupplyRequestItemId, pair.MemberOrchardId), out var previous) || previous.Quantity != pair.Quantity)
            {
                changes.Add(pair);
            }
            final[(pair.SupplyRequestItemId, pair.MemberOrchardId)] = pair;
        }
        var warnings = new List<AllocationWarning>();
        var supplyToItem = supplyItems.ToDictionary(i => i.SupplyRequestItemId, i => i.ContractItemId);
        var committed = activeCommitments.GroupBy(p => (p.SupplyRequestItemId, p.MemberOrchardId))
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Quantity));
        var totals = final.Values.GroupBy(p => supplyToItem[p.SupplyRequestItemId])
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Quantity));
        foreach (var target in targets)
        {
            var total = totals.GetValueOrDefault(target.ContractItemId);
            if (total < target.RequiredQuantity)
            {
                warnings.Add(new AllocationWarning("ContractAllocation.BelowTarget", target.ContractItemId, null, null));
            }
            else if (total > target.MaximumQuantity)
            {
                warnings.Add(new AllocationWarning(AboveTarget, target.ContractItemId, null, null));
            }
        }
        foreach (var pair in final.Values)
        {
            if (pair.Quantity > committed.GetValueOrDefault((pair.SupplyRequestItemId, pair.MemberOrchardId)))
            {
                warnings.Add(new AllocationWarning("ContractAllocation.AboveCommitment", supplyToItem[pair.SupplyRequestItemId],
                    pair.SupplyRequestItemId, pair.MemberOrchardId));
            }
        }
        var awaiting = (awaitingReconfirmation ?? []).Select(p => (p.SupplyRequestItemId, p.MemberOrchardId)).ToHashSet();
        foreach (var pair in final.Values.Where(p => p.Quantity > 0m && awaiting.Contains((p.SupplyRequestItemId, p.MemberOrchardId)))
            .OrderBy(p => p.SupplyRequestItemId).ThenBy(p => p.MemberOrchardId))
        {
            warnings.Add(new AllocationWarning(TermsNotReconfirmed, supplyToItem[pair.SupplyRequestItemId], pair.SupplyRequestItemId,
                pair.MemberOrchardId));
        }
        return new AllocationPatchResult(final.Values.OrderBy(p => p.SupplyRequestItemId).ThenBy(p => p.MemberOrchardId).ToArray(),
            changes.OrderBy(p => p.SupplyRequestItemId).ThenBy(p => p.MemberOrchardId).ToArray(), warnings);
    }
}
