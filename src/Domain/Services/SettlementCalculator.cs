using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Services;

// One inspected lot of the orchard. Prices are the ones in force when the orchard recorded the lot (GBR-124).
public sealed record SettlementLot(Guid LotId, string LotCode, DateOnly DeliveryDate, Guid ContractItemId, string ItemName, decimal Accepted,
    decimal Substandard, decimal Shipped, decimal Returned, decimal UnsettledReturn, decimal? MemberPrice, decimal? SubstandardPrice, decimal ServiceFeePerUnit);

// GBR-146, GBR-149, GBR-150 (AMENDMENT-v0.9 §5): turns lots, shipments and returns of one orchard into statement lines.
public static class SettlementCalculator
{
    // paidQuota: accepted allocation plus accepted supplementary quantity of the orchard per contract item.
    public static Result<SettlementSource> CalculateOriginal(IReadOnlyList<SettlementLot> lots, IReadOnlyDictionary<Guid, decimal> paidQuota,
        IReadOnlyList<InputAdvanceInput> advances)
    {
        var lines = new List<SettlementLineInput>();
        foreach (var item in lots.GroupBy(l => l.ContractItemId))
        {
            var ordered = item.OrderBy(l => l.DeliveryDate).ThenBy(l => l.LotCode, StringComparer.Ordinal).ToArray();
            // Accepted produce within the allocation is paid even when it was never shipped; the shipped part uses the quota first.
            var quota = Math.Max(0m, paidQuota.GetValueOrDefault(item.Key) - ordered.Sum(l => l.Shipped));
            foreach (var lot in ordered)
            {
                var sold = lot.Shipped - lot.Returned;
                var unshipped = lot.Accepted - lot.Shipped;
                var paidUnshipped = Math.Min(unshipped, quota);
                quota -= paidUnshipped;
                if ((sold > 0m || paidUnshipped > 0m) && lot.MemberPrice is null || lot.Substandard > 0m && lot.SubstandardPrice is null)
                {
                    return Result.Failure<SettlementSource>(SettlementStatementErrors.PriceMissing);
                }
                Add(SettlementLineKind.Sale, lot, sold, lot.MemberPrice);
                Add(SettlementLineKind.Unshipped, lot, paidUnshipped, lot.MemberPrice);
                Add(SettlementLineKind.Substandard, lot, lot.Substandard, lot.SubstandardPrice);
                Add(SettlementLineKind.SurplusReturned, lot, unshipped - paidUnshipped, 0m);
            }
        }
        return Result.Success(new SettlementSource(lines, Fees(lots, l => l.Shipped - l.Returned), advances));

        void Add(SettlementLineKind kind, SettlementLot lot, decimal quantity, decimal? price)
        {
            if (quantity > 0m)
            {
                lines.Add(new SettlementLineInput(kind, lot.LotId, quantity, price ?? 0m));
            }
        }
    }

    // D9: goods returned after the original statement was paid are taken back at the same price, with their service fee.
    public static Result<SettlementSource> CalculateAdjustment(IReadOnlyList<SettlementLot> lots)
    {
        var returned = lots.Where(l => l.UnsettledReturn > 0m).ToArray();
        return returned.Any(l => l.MemberPrice is null)
            ? Result.Failure<SettlementSource>(SettlementStatementErrors.PriceMissing)
            : Result.Success(new SettlementSource(
                returned.Select(l => new SettlementLineInput(SettlementLineKind.Sale, l.LotId, -l.UnsettledReturn, l.MemberPrice!.Value)).ToArray(),
                Fees(returned, l => -l.UnsettledReturn), []));
    }

    private static ServiceFeeInput[] Fees(IReadOnlyList<SettlementLot> lots, Func<SettlementLot, decimal> sold) =>
        [.. lots.Where(l => l.ServiceFeePerUnit > 0m && sold(l) != 0m).GroupBy(l => (l.ContractItemId, l.ItemName, l.ServiceFeePerUnit))
            .Select(g => new ServiceFeeInput(g.Key.ItemName, g.Sum(sold), g.Key.ServiceFeePerUnit))];
}
