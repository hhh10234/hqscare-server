using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class VarietyLifecycle : BaseEntity
{
    private readonly List<LifecycleStage> _stages = [];

    private VarietyLifecycle()
    {
    }

    private VarietyLifecycle(
        Guid id,
        Guid memberOrchardId,
        Guid varietyId,
        int version,
        DateOnly effectiveDate,
        bool isCurrent)
        : base(id)
    {
        MemberOrchardId = memberOrchardId;
        VarietyId = varietyId;
        Version = version;
        EffectiveDate = effectiveDate;
        IsCurrent = isCurrent;
    }

    public Guid MemberOrchardId { get; private set; }

    public Guid VarietyId { get; private set; }

    public int Version { get; private set; } = 1;

    public DateOnly EffectiveDate { get; private set; }

    public bool IsCurrent { get; private set; } = true;

    public byte[] RowVersion { get; private set; } = [];

    public MemberOrchard? MemberOrchard { get; private set; }

    public Variety? Variety { get; private set; }

    public IReadOnlyCollection<LifecycleStage> Stages => _stages.AsReadOnly();

    public static Result<VarietyLifecycle> Create(
        Guid memberOrchardId,
        Guid varietyId,
        DateOnly effectiveDate,
        int version = 1)
    {
        if (memberOrchardId == Guid.Empty)
        {
            return Result.Failure<VarietyLifecycle>(Error.Validation("VarietyLifecycle.MemberOrchardIdRequired", "Member orchard identifier cannot be empty."));
        }

        if (varietyId == Guid.Empty)
        {
            return Result.Failure<VarietyLifecycle>(Error.Validation("VarietyLifecycle.VarietyIdRequired", "Variety identifier cannot be empty."));
        }

        if (version < 1)
        {
            return Result.Failure<VarietyLifecycle>(VarietyLifecycleErrors.InvalidVersion);
        }

        var lifecycle = new VarietyLifecycle(
            Guid.NewGuid(),
            memberOrchardId,
            varietyId,
            version,
            effectiveDate,
            isCurrent: true);

        return Result.Success(lifecycle);
    }

    public Result<LifecycleStage> AddLifecycleStage(
        int stageOrder,
        string stageName,
        string? technicalGuidance = null)
    {
        if (stageOrder <= 0)
        {
            return Result.Failure<LifecycleStage>(VarietyLifecycleErrors.InvalidStageOrder);
        }

        if (string.IsNullOrWhiteSpace(stageName))
        {
            return Result.Failure<LifecycleStage>(VarietyLifecycleErrors.StageNameRequired);
        }

        if (_stages.Any(s => s.StageOrder == stageOrder))
        {
            return Result.Failure<LifecycleStage>(VarietyLifecycleErrors.DuplicateStageOrder);
        }

        var stage = LifecycleStage.Create(
            Id,
            stageOrder,
            stageName,
            technicalGuidance);

        stage.VarietyLifecycle = this;
        _stages.Add(stage);
        return Result.Success(stage);
    }

    public Result Validate()
    {
        if (_stages.Count == 0)
        {
            return Result.Failure(VarietyLifecycleErrors.StagesRequired);
        }

        if (!_stages.Any(s => s.SeasonalStages.Count > 0))
        {
            return Result.Failure(VarietyLifecycleErrors.SeasonalStagesRequired);
        }

        return Result.Success();
    }

    public Result<VarietyLifecycle> CreateNextVersion(DateOnly newEffectiveDate)
    {
        if (!IsCurrent)
        {
            return Result.Failure<VarietyLifecycle>(VarietyLifecycleErrors.CannotUpdateHistoricalVersion);
        }

        if (newEffectiveDate < EffectiveDate)
        {
            return Result.Failure<VarietyLifecycle>(VarietyLifecycleErrors.EffectiveDatePrecedesCurrent);
        }

        IsCurrent = false;

        var newLifecycle = new VarietyLifecycle(
            Guid.NewGuid(),
            MemberOrchardId,
            VarietyId,
            Version + 1,
            newEffectiveDate,
            isCurrent: true);

        return Result.Success(newLifecycle);
    }

    public Result<VarietyLifecycle> CreateNewVersion(DateOnly newEffectiveDate)
    {
        if (newEffectiveDate < EffectiveDate)
        {
            return Result.Failure<VarietyLifecycle>(Error.Validation("VarietyLifecycle.InvalidEffectiveDate", "New version effective date must be greater than or equal to current version effective date."));
        }

        IsCurrent = false;

        var newLifecycle = new VarietyLifecycle(
            Guid.NewGuid(),
            MemberOrchardId,
            VarietyId,
            Version + 1,
            newEffectiveDate,
            isCurrent: true);

        foreach (var stage in _stages.OrderBy(s => s.StageOrder))
        {
            var newStageResult = newLifecycle.AddLifecycleStage(
                stage.StageOrder,
                stage.StageName,
                stage.TechnicalGuidance);

            if (newStageResult.IsFailure)
            {
                return Result.Failure<VarietyLifecycle>(newStageResult.Error);
            }

            var newStage = newStageResult.Value;

            foreach (var seasonalStage in stage.SeasonalStages.OrderBy(s => s.StageOrder))
            {
                var newSeasonalResult = newStage.AddSeasonalStage(
                    seasonalStage.StageOrder,
                    seasonalStage.StageName);

                if (newSeasonalResult.IsFailure)
                {
                    return Result.Failure<VarietyLifecycle>(newSeasonalResult.Error);
                }

                var newSeasonalStage = newSeasonalResult.Value;

                foreach (var action in seasonalStage.CareActions)
                {
                    var newActionResult = newSeasonalStage.AddCareAction(
                        action.CareType,
                        action.Recurrence,
                        action.CycleIntervalDays,
                        action.Milestone,
                        action.Instructions,
                        action.DefaultInventoryItemId,
                        action.DefaultQuantity,
                        action.DefaultInventoryItem);

                    if (newActionResult.IsFailure)
                    {
                        return Result.Failure<VarietyLifecycle>(newActionResult.Error);
                    }
                }
            }
        }

        return Result.Success(newLifecycle);
    }
}
