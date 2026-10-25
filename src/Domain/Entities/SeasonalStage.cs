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
        string stageName)
        : base(id)
    {
        LifecycleStageId = lifecycleStageId;
        StageOrder = stageOrder;
        StageName = stageName.Trim();
    }

    public const int MaxStageNameLength = 100;

    public Guid LifecycleStageId { get; private set; }

    public int StageOrder { get; private set; }

    public string StageName { get; private set; } = string.Empty;

    public LifecycleStage? LifecycleStage { get; internal set; }

    public IReadOnlyCollection<CareAction> CareActions => _careActions.AsReadOnly();

    internal static SeasonalStage Create(
        Guid lifecycleStageId,
        int stageOrder,
        string stageName)
    {
        return new SeasonalStage(
            Guid.NewGuid(),
            lifecycleStageId,
            stageOrder,
            stageName);
    }

    public Result<CareAction> AddCareAction(
        string careType,
        CareActionRecurrence recurrence,
        int? cycleIntervalDays,
        string? milestone,
        string? instructions = null,
        Guid? defaultInventoryItemId = null,
        decimal? defaultQuantity = null,
        InventoryItem? defaultInventoryItem = null)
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

        if (defaultInventoryItemId.HasValue)
        {
            if (defaultInventoryItem == null)
            {
                return Result.Failure<CareAction>(Error.Validation("CareAction.InventoryItemRequired", "Default inventory item entity is required to validate orchard ownership."));
            }

            if (defaultInventoryItem.Id != defaultInventoryItemId.Value)
            {
                return Result.Failure<CareAction>(Error.Validation("CareAction.InventoryItemMismatch", "Default inventory item does not match identifier."));
            }

            var targetOrchardId = LifecycleStage?.VarietyLifecycle?.MemberOrchardId;
            if (!targetOrchardId.HasValue)
            {
                return Result.Failure<CareAction>(Error.Validation("CareAction.LifecycleOrchardUnverifiable", "Variety lifecycle parent must be attached to verify orchard ownership."));
            }

            if (defaultInventoryItem.MemberOrchardId != targetOrchardId.Value)
            {
                return Result.Failure<CareAction>(VarietyLifecycleErrors.CrossOrchardInventoryItem);
            }
        }

        var careAction = CareAction.Create(
            Id,
            careType,
            recurrence,
            cycleIntervalDays,
            milestone,
            instructions,
            defaultInventoryItemId,
            defaultQuantity);

        careAction.DefaultInventoryItem = defaultInventoryItem;
        _careActions.Add(careAction);
        return Result.Success(careAction);
    }
}
