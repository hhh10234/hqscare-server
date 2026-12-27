using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

public sealed class CropSeasonStage : BaseEntity
{
    private readonly List<ExpectedCare> _expectedCares = [];
    private readonly List<StageReview> _reviews = [];

    private CropSeasonStage()
    {
    }

    private CropSeasonStage(
        Guid id,
        Guid cropSeasonId,
        Guid seasonalStageId,
        int stageOrder,
        string stageName,
        DateOnly expectedReviewDate)
        : base(id)
    {
        CropSeasonId = cropSeasonId;
        SeasonalStageId = seasonalStageId;
        StageOrder = stageOrder;
        StageName = stageName.Trim();
        Status = CropSeasonStageStatus.NotStarted;
        ExpectedReviewDate = expectedReviewDate;
        StartDate = null;
        EndDate = null;
    }

    public const int MaxStageNameLength = 100;

    public Guid CropSeasonId { get; private set; }

    public Guid SeasonalStageId { get; private set; }

    public int StageOrder { get; private set; }

    public string StageName { get; private set; } = string.Empty;

    public CropSeasonStageStatus Status { get; private set; } = CropSeasonStageStatus.NotStarted;

    public DateOnly ExpectedReviewDate { get; private set; }

    public DateOnly? StartDate { get; private set; }

    public DateOnly? EndDate { get; private set; }

    public CropSeason? CropSeason { get; private set; }

    public SeasonalStage? SeasonalStage { get; private set; }

    public IReadOnlyCollection<ExpectedCare> ExpectedCares => _expectedCares.AsReadOnly();

    public IReadOnlyCollection<StageReview> Reviews => _reviews.AsReadOnly();

    internal static CropSeasonStage Create(
        Guid cropSeasonId,
        Guid seasonalStageId,
        int stageOrder,
        string stageName,
        DateOnly expectedReviewDate,
        Guid? id = null)
    {
        return new CropSeasonStage(
            id ?? Guid.NewGuid(),
            cropSeasonId,
            seasonalStageId,
            stageOrder,
            stageName,
            expectedReviewDate);
    }

    internal bool TryChangeProtocol(SeasonalStage stage, IReadOnlyDictionary<Guid, Guid> mapping)
    {
        foreach (var expected in ExpectedCares.Where(e => e.ComplianceStatus is not
            (ExpectedCareComplianceStatus.Verified or ExpectedCareComplianceStatus.ExceptionApproved)))
        {
            var candidates = stage.CareActions.Where(a => mapping.TryGetValue(expected.Id, out var id)
                ? a.Id == id : a.CareType == expected.CareAction?.CareType).ToArray();
            if (candidates.Length != 1 || !expected.TryChangeProtocol(candidates[0]))
            {
                return false;
            }
        }

        SeasonalStage = stage;
        SeasonalStageId = stage.Id;
        StageName = stage.StageName;
        return true;
    }

    internal void Activate(DateOnly startDate)
    {
        Status = CropSeasonStageStatus.Active;
        StartDate = startDate;
        EndDate = null;
    }

    internal void Close(DateOnly endDate)
    {
        Status = CropSeasonStageStatus.Closed;
        EndDate = endDate;
    }

    internal ExpectedCare AddExpectedCare(
        Guid careActionId,
        DateOnly expectedDate,
        CareEnforcementLevel enforcementLevel = CareEnforcementLevel.Mandatory,
        Guid? assignedOwnerUserId = null,
        int allowedToleranceDays = CareAction.DefaultAllowedToleranceDays)
    {
        var expectedCare = ExpectedCare.Create(
            Id,
            careActionId,
            expectedDate,
            enforcementLevel,
            assignedOwnerUserId,
            allowedToleranceDays);
        _expectedCares.Add(expectedCare);
        return expectedCare;
    }

    internal void UpdateExpectedCareDate(
        Guid careActionId,
        DateOnly newDate,
        int allowedToleranceDays = CareAction.DefaultAllowedToleranceDays)
    {
        var existing = _expectedCares.FirstOrDefault(e => e.CareActionId == careActionId);
        if (existing != null)
        {
            existing.UpdateDate(newDate, allowedToleranceDays);
        }
    }

    internal StageReview AddReview(
        DateOnly reviewDate,
        string observations,
        StageReviewDecision decision,
        string? reason,
        DateOnly? nextReviewDate)
    {
        var review = StageReview.Create(
            Id,
            reviewDate,
            observations,
            decision,
            reason,
            nextReviewDate);

        _reviews.Add(review);
        return review;
    }
}
