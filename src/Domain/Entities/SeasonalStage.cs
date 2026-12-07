using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

namespace HQSCare.Domain.Entities;

public sealed class SeasonalStage : BaseEntity
{
    private readonly List<CareAction> _careActions = [];

    private SeasonalStage()
    {
    }

    private SeasonalStage(
        Guid id,
        Guid lifecycleStageId,
        int stageOrder,
        string stageName,
        int? expectedDurationDays,
        string? description,
        string? transitionCriteria,
        string? vietGapClauseRef)
        : base(id)
    {
        LifecycleStageId = lifecycleStageId;
        StageOrder = stageOrder;
        StageName = stageName.Trim();
        ExpectedDurationDays = expectedDurationDays;
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        TransitionCriteria = string.IsNullOrWhiteSpace(transitionCriteria) ? null : transitionCriteria.Trim();
        VietGapClauseRef = string.IsNullOrWhiteSpace(vietGapClauseRef) ? null : vietGapClauseRef.Trim();
    }

    public const int MaxStageNameLength = 100;
    public const int MaxDescriptionLength = 500;
    public const int MaxTransitionCriteriaLength = 500;
    public const int MaxVietGapClauseRefLength = 100;

    public Guid LifecycleStageId { get; private set; }

    public int StageOrder { get; private set; }

    public string StageName { get; private set; } = string.Empty;

    public int? ExpectedDurationDays { get; private set; }

    public string? Description { get; private set; }

    public string? TransitionCriteria { get; private set; }

    public string? VietGapClauseRef { get; private set; }

    public LifecycleStage? LifecycleStage { get; internal set; }

    public IReadOnlyCollection<CareAction> CareActions => _careActions.AsReadOnly();

    internal static SeasonalStage Create(
        Guid lifecycleStageId,
        int stageOrder,
        string stageName,
        int? expectedDurationDays = null,
        string? description = null,
        string? transitionCriteria = null,
        string? vietGapClauseRef = null)
    {
        return new SeasonalStage(
            Guid.NewGuid(),
            lifecycleStageId,
            stageOrder,
            stageName,
            expectedDurationDays,
            description,
            transitionCriteria,
            vietGapClauseRef);
    }

    public Result<CareAction> AddCareAction(
        string careType,
        CareActionRecurrence recurrence,
        int? cycleIntervalDays,
        string? milestone,
        string? instructions = null,
        Guid? defaultInputProductId = null,
        decimal? defaultQuantity = null,
        InputProduct? defaultInputProduct = null,
        CareEnforcementLevel enforcementLevel = CareEnforcementLevel.Recommended,
        string? vietGapCriterionCode = null,
        int allowedToleranceDays = CareAction.DefaultAllowedToleranceDays,
        string? recommendedDosage = null,
        int? preHarvestCutoffDays = null)
    {
        if (string.IsNullOrWhiteSpace(careType))
        {
            return Result.Failure<CareAction>(VarietyLifecycleErrors.CareTypeRequired);
        }

        if (recurrence == CareActionRecurrence.Recurring)
        {
            if (!cycleIntervalDays.HasValue || cycleIntervalDays.Value <= 0 || !string.IsNullOrWhiteSpace(milestone))
            {
                return Result.Failure<CareAction>(VarietyLifecycleErrors.InvalidRecurrenceRule);
            }
        }
        else if (recurrence == CareActionRecurrence.OneTime)
        {
            if (string.IsNullOrWhiteSpace(milestone) || cycleIntervalDays.HasValue)
            {
                return Result.Failure<CareAction>(VarietyLifecycleErrors.InvalidRecurrenceRule);
            }
        }

        if (defaultQuantity.HasValue && defaultQuantity.Value <= 0m)
        {
            return Result.Failure<CareAction>(VarietyLifecycleErrors.InvalidDefaultQuantity);
        }

        if (allowedToleranceDays < 0)
        {
            return Result.Failure<CareAction>(VarietyLifecycleErrors.InvalidToleranceDays);
        }

        if (preHarvestCutoffDays.HasValue && preHarvestCutoffDays.Value < 0)
        {
            return Result.Failure<CareAction>(VarietyLifecycleErrors.InvalidPreHarvestCutoffDays);
        }

        if (defaultInputProductId.HasValue)
        {
            if (defaultInputProduct is null)
            {
                return Result.Failure<CareAction>(Error.Validation("CareAction.InputProductRequired", "Default input product entity is required to validate VietGAP compliance."));
            }

            if (defaultInputProduct.Id != defaultInputProductId.Value)
            {
                return Result.Failure<CareAction>(Error.Validation("CareAction.InputProductMismatch", "Default input product does not match identifier."));
            }

            if (defaultInputProduct.VietGapPermittedStatus == VietGapPermittedStatus.Prohibited)
            {
                return Result.Failure<CareAction>(VarietyLifecycleErrors.ProhibitedInputProduct);
            }
        }

        var careAction = CareAction.Create(
            Id,
            careType,
            recurrence,
            cycleIntervalDays,
            milestone,
            instructions,
            defaultInputProductId,
            defaultQuantity,
            enforcementLevel,
            vietGapCriterionCode,
            allowedToleranceDays,
            recommendedDosage,
            preHarvestCutoffDays);

        careAction.DefaultInputProduct = defaultInputProduct;
        careAction.SeasonalStage = this;
        _careActions.Add(careAction);
        return Result.Success(careAction);
    }
}
