using HQSCare.Application.Features.SupplyCapacity.Contracts;

namespace HQSCare.Application.Features.SupplyCapacity.Common;

// GBR-153 (AMENDMENT-v0.9 §6): expected yield is spread evenly over the days of the expected harvest period.
public static class SupplyCapacityCalculator
{
    public static SupplyCapacityResponse ByMonth(SupplyCapacityFacts facts, DateOnly from, DateOnly to)
    {
        var months = new List<SupplyCapacityMonthResponse>();
        for (var month = new DateOnly(from.Year, from.Month, 1); month <= to; month = month.AddMonths(1))
        {
            var last = month.AddMonths(1).AddDays(-1);
            var rows = facts.OrchardNames.Select(orchard => Row(facts, orchard.Key, orchard.Value, month, last))
                .Where(r => r.ExpectedKg != 0m || r.CommittedKg != 0m || r.DeliveredKg != 0m)
                .OrderBy(r => r.OrchardName, StringComparer.Ordinal).ToArray();
            months.Add(new SupplyCapacityMonthResponse(month, rows.Sum(r => r.ExpectedKg), rows.Sum(r => r.CommittedKg), rows.Sum(r => r.DeliveredKg),
                rows.Sum(r => r.AvailableKg), rows));
        }
        return new SupplyCapacityResponse(facts.Seasons.Count > 0,
            facts.Commitments.Any(c => c.OutstandingKg is null) || facts.Deliveries.Any(d => d.Kg is null), months);
    }

    // MSG-132: null when the orchard has no expected yield to compare with.
    public static decimal? RemainingKg(SupplyCapacityFacts facts, Guid? excludedCommitmentId) => facts.Seasons.Count == 0
        ? null
        : facts.Seasons.Sum(s => s.YieldKg) - facts.Deliveries.Sum(d => d.Kg ?? 0m) -
            facts.Commitments.Where(c => c.CommitmentId != excludedCommitmentId).Sum(c => c.OutstandingKg ?? 0m);

    private static SupplyCapacityOrchardResponse Row(SupplyCapacityFacts facts, Guid orchardId, string name, DateOnly first, DateOnly last)
    {
        var expected = facts.Seasons.Where(s => s.OrchardId == orchardId).Sum(s => Share(s, first, last));
        var committed = facts.Commitments.Where(c => c.OrchardId == orchardId && c.DeliveryDeadline >= first && c.DeliveryDeadline <= last)
            .Sum(c => c.OutstandingKg ?? 0m);
        var delivered = facts.Deliveries.Where(d => d.OrchardId == orchardId && d.DeliveryDate >= first && d.DeliveryDate <= last).Sum(d => d.Kg ?? 0m);
        return new SupplyCapacityOrchardResponse(orchardId, name, expected, committed, delivered, expected - committed - delivered);
    }

    private static decimal Share(CapacitySeason season, DateOnly first, DateOnly last)
    {
        var start = season.From > first ? season.From : first;
        var end = season.To < last ? season.To : last;
        if (end < start)
        {
            return 0m;
        }
        var days = end.DayNumber - start.DayNumber + 1;
        return decimal.Round(season.YieldKg * days / (season.To.DayNumber - season.From.DayNumber + 1), 2);
    }
}
