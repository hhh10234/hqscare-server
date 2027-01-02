using HQSCare.Application.Features.SupplyCapacity.Contracts;
using HQSCare.Domain.Services;

namespace HQSCare.Application.Features.SupplyCapacity.Common;

// UC-100, GBR-153, GBR-159 (AMENDMENT-v0.14): how much the cooperative can still promise, as a range between a poor and a good season.
public static class SupplyCapacityCalculator
{
    private const int MaxMonths = 12;

    private sealed record Supply(CapacityEstimate Season, DateOnly From, decimal LowKg, decimal HighKg);

    public static SupplyCapacityResponse Outlook(SupplyOutlookFacts facts, DateOnly today, DateOnly? deliverBy)
    {
        var supplies = facts.Estimates.Select(season => Left(season, today)).ToArray();
        // A contract past its deadline is owed today.
        var promises = facts.Promises.Where(p => p.OutstandingKg > 0m)
            .Select(p => (Day: p.Deadline < today ? today : p.Deadline, Kg: p.OutstandingKg!.Value)).ToArray();
        return new SupplyCapacityResponse(facts.Promises.Where(p => p.Deadline < today).Sum(p => p.OutstandingKg ?? 0m),
            facts.Promises.Any(p => p.OutstandingKg is null) || facts.Quotas.Any(q => q.OutstandingKg is null), Months(), ByDeadline(), Orchards(),
            facts.WithoutEstimate.Where(o => supplies.All(s => s.Season.OrchardId != o.OrchardId)).OrderBy(o => o.OrchardName, StringComparer.Ordinal)
                .Select(o => new OrchardWithoutEstimateResponse(o.OrchardId, o.OrchardName)).ToArray());

        IReadOnlyList<SupplyCapacityMonthResponse> Months()
        {
            if (supplies.Length == 0)
            {
                return [];
            }
            var end = supplies.Select(s => s.Season.To).Concat(promises.Select(p => p.Day)).Append(today).Max();
            return [.. Enumerable.Range(0, MaxMonths).Select(new DateOnly(today.Year, today.Month, 1).AddMonths).TakeWhile(month => month <= end).Select(month =>
            {
                var last = month.AddMonths(1).AddDays(-1);
                var (low, high) = Available(last);
                return new SupplyCapacityMonthResponse(month, SupplyBy(last, s => s.LowKg), SupplyBy(last, s => s.HighKg), PromisedBy(last), low, high);
            })];
        }

        SupplyCapacityByDeadlineResponse? ByDeadline()
        {
            if (deliverBy is not { } day || supplies.Length == 0)
            {
                return null;
            }
            var (low, high) = Available(day);
            return new SupplyCapacityByDeadlineResponse(day, low, high);
        }

        IReadOnlyList<SupplyCapacityOrchardResponse> Orchards()
        {
            var accepted = facts.Quotas.GroupBy(q => q.OrchardId).ToDictionary(g => g.Key, g => g.Sum(q => q.OutstandingKg ?? 0m));
            return [.. supplies.GroupBy(s => (s.Season.OrchardId, s.Season.OrchardName)).Select(g =>
            {
                var (low, high, taken) = (g.Sum(s => s.LowKg), g.Sum(s => s.HighKg), accepted.GetValueOrDefault(g.Key.OrchardId));
                return new SupplyCapacityOrchardResponse(g.Key.OrchardId, g.Key.OrchardName, g.Min(s => s.Season.From), g.Max(s => s.Season.To), low, high, taken,
                    low - taken, high - taken);
            }).OrderByDescending(o => o.FreeLowKg).ThenByDescending(o => o.FreeHighKg).ThenBy(o => o.OrchardName, StringComparer.Ordinal)];
        }

        // What may still be promised for a day must also leave enough for every contract due later.
        (decimal Low, decimal High) Available(DateOnly day)
        {
            var days = promises.Select(p => p.Day).Where(d => d > day).Append(day).Distinct().ToArray();
            return (days.Min(d => SupplyBy(d, s => s.LowKg) - PromisedBy(d)), days.Min(d => SupplyBy(d, s => s.HighKg) - PromisedBy(d)));
        }

        decimal PromisedBy(DateOnly day) => promises.Where(p => p.Day <= day).Sum(p => p.Kg);

        // What is left to pick comes evenly over the days left.
        decimal SupplyBy(DateOnly day, Func<Supply, decimal> kg) => decimal.Round(supplies.Where(s => day >= s.From && s.Season.To >= s.From).Sum(s =>
        {
            var until = day < s.Season.To ? day : s.Season.To;
            return kg(s) * (until.DayNumber - s.From.DayNumber + 1) / (s.Season.To.DayNumber - s.From.DayNumber + 1);
        }), 2, MidpointRounding.AwayFromZero);
    }

    // Goods already shipped or in stock cover the first tranches; the rest is owed by the deadline of its own tranche.
    public static IEnumerable<CapacityPromise> Promises(decimal requiredQuantity, decimal coveredQuantity, DateOnly deadline,
        IReadOnlyList<(DateOnly Deadline, decimal Quantity)> tranches, decimal? kgPerUnit)
    {
        var covered = coveredQuantity;
        foreach (var (day, quantity) in tranches.Count == 0 ? [(deadline, requiredQuantity)] : tranches)
        {
            var owed = Math.Max(0m, quantity - covered);
            covered = Math.Max(0m, covered - quantity);
            if (owed > 0m)
            {
                yield return new CapacityPromise(day, owed * kgPerUnit);
            }
        }
    }

    // MSG-132: null when the orchard has no estimate to compare with.
    public static decimal? RemainingKg(SupplyCapacityFacts facts, Guid? excludedCommitmentId) => facts.Seasons.Count == 0
        ? null
        : facts.Seasons.Sum(s => s.YieldKg) - facts.Deliveries.Sum(d => d.Kg ?? 0m) -
            facts.Commitments.Where(c => c.CommitmentId != excludedCommitmentId).Sum(c => c.OutstandingKg ?? 0m);

    private static Supply Left(CapacityEstimate season, DateOnly today)
    {
        var from = season.From < today ? today : season.From;
        if (season.To < from)
        {
            return new Supply(season, from, 0m, 0m);
        }
        var range = YieldEstimate.Range(season.MiddleKg);
        return new Supply(season, from, Math.Max(0m, range.LowKg - season.HarvestedKg), Math.Max(0m, range.HighKg - season.HarvestedKg));
    }
}
