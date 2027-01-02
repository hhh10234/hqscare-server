using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Services;

namespace HQSCare.Application.Features.CropSeasons.Common;

// GBR-153: citrus tends to bear heavily one year and lightly the next, so up to three earlier seasons are averaged.
public static class YieldHistory
{
    public const int MaxSeasons = 3;

    // Seasons are given from the latest to the earliest.
    public static YieldHistoryResponse Build(DateOnly seasonStart, IReadOnlyList<PreviousSeasonYieldResponse> seasons)
    {
        if (seasons.Count == 0)
        {
            return new YieldHistoryResponse([], null, null, null, YieldEstimate.Margin * 100m);
        }
        var used = seasons.Take(MaxSeasons).ToArray();
        // The same days as last time, moved by whole years into this season.
        var years = 0;
        while (used[0].HarvestFrom.AddYears(years) < seasonStart)
        {
            years++;
        }
        return new YieldHistoryResponse(used, decimal.Round(used.Average(s => s.HarvestedKg), 2, MidpointRounding.AwayFromZero),
            used[0].HarvestFrom.AddYears(years), used[0].HarvestTo.AddYears(years), YieldEstimate.Margin * 100m);
    }
}
