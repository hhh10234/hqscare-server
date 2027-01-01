namespace HQSCare.Application.Features.CropSeasons.Contracts;

// UC-100: what the estimate of a season starts from. AverageKg and the suggested period are null when no earlier season has a harvest.
// MarginPercent is how far "less" and "more" move the average, and how wide the range around the result is.
public sealed record YieldHistoryResponse(IReadOnlyList<PreviousSeasonYieldResponse> Seasons, decimal? AverageKg, DateOnly? SuggestedHarvestFrom,
    DateOnly? SuggestedHarvestTo, decimal MarginPercent);

// HarvestedKg leaves the discarded part out.
public sealed record PreviousSeasonYieldResponse(Guid CropSeasonId, string SeasonName, decimal HarvestedKg, DateOnly HarvestFrom, DateOnly HarvestTo);
