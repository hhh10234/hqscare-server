namespace HQSCare.Application.Features.CropSeasons.Contracts;

public sealed record AdjustCarePlanRequest
{
    public Guid? CareActionId { get; init; }
    public string? AdjustedRule { get; init; }
    public string? Reason { get; init; }
    // Omission defaults to the Vietnam business date.
    public DateOnly? EffectiveDate { get; init; }
    public int? NewCycleIntervalDays { get; init; }
    public DateOnly? NewOneTimeDate { get; init; }
    public string? RowVersion { get; init; }
}

public sealed record ApplySeasonalCarePlanRequest
{
    public string? RowVersion { get; init; }
    public IReadOnlyDictionary<Guid, DateOnly>? OneTimeDates { get; init; }
    public IReadOnlyDictionary<Guid, DateOnly>? ExpectedReviewDates { get; init; }
}

public sealed record CreateCropSeasonRequest(
    Guid? MemberOrchardId,
    Guid? ZoneId,
    Guid? VarietyId,
    Guid? CurrentLifecycleStageId,
    Guid? BaselineLifecycleId,
    Guid? InitialSeasonalStageId,
    string? SeasonName,
    DateOnly? StartDate,
    DateOnly? EndDate = null,
    IReadOnlyDictionary<Guid, DateOnly>? OneTimeDates = null,
    IReadOnlyDictionary<Guid, DateOnly>? ExpectedReviewDates = null,
    decimal? ExpectedYieldKg = null,
    DateOnly? ExpectedHarvestFrom = null,
    DateOnly? ExpectedHarvestTo = null,
    Guid? RequestId = null,
    Guid? RecipientId = null);

public sealed record ReviewStageRequest
{
    public DateOnly? ReviewDate { get; init; }
    public string? FieldObservations { get; init; }
    public string? Decision { get; init; }
    public string? Reason { get; init; }
    public DateOnly? NextReviewDate { get; init; }
    public IReadOnlyDictionary<Guid, DateOnly>? NextStageOneTimeDates { get; init; }
    public string? RowVersion { get; init; }
}
