using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class LifecycleStage : BaseEntity
{
    private readonly List<SeasonalStage> _seasonalStages = [];

    private LifecycleStage()
    {
    }

    private LifecycleStage(
        Guid id,
        Guid varietyLifecycleId,
        int stageOrder,
        string stageName,
        string? technicalGuidance,
        string? description,
        string? vietGapClauseRef)
        : base(id)
    {
        VarietyLifecycleId = varietyLifecycleId;
        StageOrder = stageOrder;
        StageName = stageName.Trim();
        TechnicalGuidance = string.IsNullOrWhiteSpace(technicalGuidance) ? null : technicalGuidance.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        VietGapClauseRef = string.IsNullOrWhiteSpace(vietGapClauseRef) ? null : vietGapClauseRef.Trim();
    }

    public const int MaxStageNameLength = 100;
    public const int MaxDescriptionLength = 500;
    public const int MaxVietGapClauseRefLength = 100;

    public Guid VarietyLifecycleId { get; private set; }

    public int StageOrder { get; private set; }

    public string StageName { get; private set; } = string.Empty;

    public string? TechnicalGuidance { get; private set; }

    public string? Description { get; private set; }

    public string? VietGapClauseRef { get; private set; }

    public VarietyLifecycle? VarietyLifecycle { get; internal set; }

    public IReadOnlyCollection<SeasonalStage> SeasonalStages => _seasonalStages.AsReadOnly();

    internal static LifecycleStage Create(
        Guid varietyLifecycleId,
        int stageOrder,
        string stageName,
        string? technicalGuidance = null,
        string? description = null,
        string? vietGapClauseRef = null)
    {
        return new LifecycleStage(
            Guid.NewGuid(),
            varietyLifecycleId,
            stageOrder,
            stageName,
            technicalGuidance,
            description,
            vietGapClauseRef);
    }

    public Result<SeasonalStage> AddSeasonalStage(
        int stageOrder,
        string stageName,
        int? expectedDurationDays = null,
        string? description = null,
        string? transitionCriteria = null,
        string? vietGapClauseRef = null)
    {
        if (stageOrder <= 0)
        {
            return Result.Failure<SeasonalStage>(VarietyLifecycleErrors.InvalidStageOrder);
        }

        if (string.IsNullOrWhiteSpace(stageName))
        {
            return Result.Failure<SeasonalStage>(VarietyLifecycleErrors.StageNameRequired);
        }

        if (expectedDurationDays.HasValue && expectedDurationDays.Value <= 0)
        {
            return Result.Failure<SeasonalStage>(VarietyLifecycleErrors.InvalidExpectedDurationDays);
        }

        if (_seasonalStages.Any(s => s.StageOrder == stageOrder))
        {
            return Result.Failure<SeasonalStage>(VarietyLifecycleErrors.DuplicateStageOrder);
        }

        var stage = SeasonalStage.Create(
            Id,
            stageOrder,
            stageName,
            expectedDurationDays,
            description,
            transitionCriteria,
            vietGapClauseRef);

        stage.LifecycleStage = this;
        _seasonalStages.Add(stage);
        return Result.Success(stage);
    }
}
