using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.CropSeasons.Common;

public sealed record AdjustCarePlanContext
{
    public required CropSeason Season { get; init; }
    public required Guid OwnerId { get; init; }
    public required Guid ActiveStageId { get; init; }
    public required Guid CareActionId { get; init; }
    public required DateOnly EffectiveDate { get; init; }
    public required int PendingLoadLimit { get; init; }
    public bool HasDuplicateForEffectiveDate { get; init; }
    public bool HasBlockingFailedPredecessor { get; init; }
    public bool HasAppliedAtOrAfterEffectiveDate { get; init; }
    public bool HasPendingExceptionReview { get; init; }
    public int OlderPendingCount { get; init; }
    public DateTimeOffset? LatestVerifiedAtUtc { get; init; }
    public string? ObservedOriginalRule { get; init; }
}
