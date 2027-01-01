using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Services;

namespace HQSCare.Domain.Entities;

// FE-02 AMENDMENT-v0.14 (UC-100, GBR-153): what the orchard expects to harvest, used only for the cooperative supply capacity.
public sealed partial class CropSeason
{
    public const decimal MaxExpectedYieldKg = 99_999_999_999_999.9999m;

    /// <summary>Middle of the estimate; the cooperative only ever sees the range around it.</summary>
    public decimal? ExpectedYieldKg { get; private set; }

    /// <summary>What the zone gave before, from its closed seasons or from what the owner remembers. Null for estimates entered before v0.14.</summary>
    public decimal? PreviousYieldKg { get; private set; }

    public YieldOutlook? YieldOutlook { get; private set; }

    public DateOnly? ExpectedHarvestFrom { get; private set; }

    public DateOnly? ExpectedHarvestTo { get; private set; }

    // All values are given together, or none of them to clear the estimate.
    public Result SetExpectedYield(YieldOutlook? outlook, decimal? previousYieldKg, DateOnly? harvestFrom, DateOnly? harvestTo)
    {
        if (Status != CropSeasonStatus.Active)
        {
            return Result.Failure(CropSeasonErrors.SeasonNotActive);
        }
        var cleared = outlook is null && previousYieldKg is null && harvestFrom is null && harvestTo is null;
        if (!cleared && (outlook is not { } view || !Enum.IsDefined(view) || previousYieldKg is not (> 0m and <= MaxExpectedYieldKg / 2m) ||
            decimal.Round(previousYieldKg.Value, 2) != previousYieldKg || harvestFrom is not { } from || harvestTo is not { } to || to < from ||
            from < StartDate || to > from.AddYears(1)))
        {
            return Result.Failure(CropSeasonErrors.ExpectedYieldInvalid);
        }
        ExpectedYieldKg = cleared ? null : YieldEstimate.MiddleKg(previousYieldKg!.Value, outlook!.Value);
        PreviousYieldKg = previousYieldKg;
        YieldOutlook = outlook;
        ExpectedHarvestFrom = harvestFrom;
        ExpectedHarvestTo = harvestTo;
        return Result.Success();
    }
}
