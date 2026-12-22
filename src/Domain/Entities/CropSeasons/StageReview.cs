using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

public sealed class StageReview : BaseEntity
{
    private StageReview()
    {
    }

    private StageReview(
        Guid id,
        Guid cropSeasonStageId,
        DateOnly reviewDate,
        string fieldObservations,
        StageReviewDecision decision,
        string? reason,
        DateOnly? nextReviewDate)
        : base(id)
    {
        CropSeasonStageId = cropSeasonStageId;
        ReviewDate = reviewDate;
        FieldObservations = fieldObservations.Trim();
        Decision = decision;
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        NextReviewDate = nextReviewDate;
    }

    public const int MaxObservationsLength = 1000;
    public const int MaxReasonLength = 500;

    public Guid CropSeasonStageId { get; private set; }

    public DateOnly ReviewDate { get; private set; }

    public string FieldObservations { get; private set; } = string.Empty;

    public StageReviewDecision Decision { get; private set; }

    public string? Reason { get; private set; }

    public DateOnly? NextReviewDate { get; private set; }

    public CropSeasonStage? CropSeasonStage { get; private set; }

    internal static StageReview Create(
        Guid cropSeasonStageId,
        DateOnly reviewDate,
        string fieldObservations,
        StageReviewDecision decision,
        string? reason,
        DateOnly? nextReviewDate)
    {
        return new StageReview(
            Guid.NewGuid(),
            cropSeasonStageId,
            reviewDate,
            fieldObservations,
            decision,
            reason,
            nextReviewDate);
    }
}
