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
        string? technicalGuidance)
        : base(id)
    {
        VarietyLifecycleId = varietyLifecycleId;
        StageOrder = stageOrder;
        StageName = stageName.Trim();
        TechnicalGuidance = string.IsNullOrWhiteSpace(technicalGuidance) ? null : technicalGuidance.Trim();
    }

    public const int MaxStageNameLength = 100;

    public Guid VarietyLifecycleId { get; private set; }

    public int StageOrder { get; private set; }

    public string StageName { get; private set; } = string.Empty;

    public string? TechnicalGuidance { get; private set; }

    public VarietyLifecycle? VarietyLifecycle { get; internal set; }

    public IReadOnlyCollection<SeasonalStage> SeasonalStages => _seasonalStages.AsReadOnly();

    internal static LifecycleStage Create(
        Guid varietyLifecycleId,
        int stageOrder,
        string stageName,
        string? technicalGuidance = null)
    {
        return new LifecycleStage(
            Guid.NewGuid(),
            varietyLifecycleId,
            stageOrder,
            stageName,
            technicalGuidance);
    }

    public Result<SeasonalStage> AddSeasonalStage(
        int stageOrder,
        string stageName)
    {
        if (stageOrder <= 0)
        {
            return Result.Failure<SeasonalStage>(VarietyLifecycleErrors.InvalidStageOrder);
        }

        if (string.IsNullOrWhiteSpace(stageName))
        {
            return Result.Failure<SeasonalStage>(VarietyLifecycleErrors.StageNameRequired);
        }

        if (_seasonalStages.Any(s => s.StageOrder == stageOrder))
        {
            return Result.Failure<SeasonalStage>(VarietyLifecycleErrors.DuplicateStageOrder);
        }

        var stage = SeasonalStage.Create(
            Id,
            stageOrder,
            stageName);

        stage.LifecycleStage = this;
        _seasonalStages.Add(stage);
        return Result.Success(stage);
    }
}
