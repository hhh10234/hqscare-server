using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Services;

/// <summary>A quantity nobody can know exactly yet: what a poor and what a good season would give.</summary>
public readonly record struct YieldRange(decimal LowKg, decimal HighKg);

/// <summary>
/// GBR-153: an orchard estimates a season from the previous ones of the same zone and variety. Growers judge the crop against last year's, and even
/// counting fruit on sample trees is only about 75 to 85% right, so the estimate is always shown as a range and never as one exact figure.
/// </summary>
public static class YieldEstimate
{
    /// <summary>Half the width of the range, and how much "less" or "more" moves the previous season.</summary>
    public const decimal Margin = 0.25m;

    public static decimal MiddleKg(decimal previousKg, YieldOutlook outlook) => decimal.Round(previousKg * outlook switch
    {
        YieldOutlook.Less => 1m - Margin,
        YieldOutlook.More => 1m + Margin,
        _ => 1m
    }, 2, MidpointRounding.AwayFromZero);

    public static YieldRange Range(decimal middleKg)
    {
        // Round figures only: a step of 100 kg from one tonne up.
        var step = middleKg >= 1_000m ? 100m : middleKg >= 100m ? 10m : 1m;
        return new YieldRange(Round(middleKg * (1m - Margin), step), Round(middleKg * (1m + Margin), step));
    }

    private static decimal Round(decimal kg, decimal step) => decimal.Round(kg / step, 0, MidpointRounding.AwayFromZero) * step;
}
