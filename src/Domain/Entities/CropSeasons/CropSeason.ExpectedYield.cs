using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

// FE-02 AMENDMENT-v0.9 §6 (UC-100, GBR-153): what the orchard expects to harvest, used only for the cooperative supply capacity.
public sealed partial class CropSeason
{
    public const decimal MaxExpectedYieldKg = 99_999_999_999_999.9999m;

    public decimal? ExpectedYieldKg { get; private set; }

    public DateOnly? ExpectedHarvestFrom { get; private set; }

    public DateOnly? ExpectedHarvestTo { get; private set; }

    // All three values are given together, or none of them to clear the estimate.
    public Result SetExpectedYield(decimal? yieldKg, DateOnly? harvestFrom, DateOnly? harvestTo)
    {
        if (Status != CropSeasonStatus.Active)
        {
            return Result.Failure(CropSeasonErrors.SeasonNotActive);
        }
        var cleared = yieldKg is null && harvestFrom is null && harvestTo is null;
        if (!cleared && (yieldKg is not (> 0m and <= MaxExpectedYieldKg) || decimal.Round(yieldKg.Value, 4) != yieldKg ||
            harvestFrom is not { } from || harvestTo is not { } to || to < from || from < StartDate || from.Year == 9999 || to > from.AddYears(1)))
        {
            return Result.Failure(CropSeasonErrors.ExpectedYieldInvalid);
        }
        ExpectedYieldKg = yieldKg;
        ExpectedHarvestFrom = harvestFrom;
        ExpectedHarvestTo = harvestTo;
        return Result.Success();
    }
}
