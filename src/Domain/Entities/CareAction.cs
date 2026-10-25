using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

namespace HQSCare.Domain.Entities;

public sealed class CareAction : BaseEntity
{
    private CareAction()
    {
    }

    private CareAction(
        Guid id,
        Guid seasonalStageId,
        string careType,
        CareActionRecurrence recurrence,
        int? cycleIntervalDays,
        string? milestone,
        string? instructions,
        Guid? defaultInventoryItemId,
        decimal? defaultQuantity)
        : base(id)
    {
        SeasonalStageId = seasonalStageId;
        CareType = careType.Trim();
        Recurrence = recurrence;
        CycleIntervalDays = cycleIntervalDays;
        Milestone = string.IsNullOrWhiteSpace(milestone) ? null : milestone.Trim();
        Instructions = string.IsNullOrWhiteSpace(instructions) ? null : instructions.Trim();
        DefaultInventoryItemId = defaultInventoryItemId;
        DefaultQuantity = defaultQuantity;
    }

    public const int MaxCareTypeLength = 100;
    public const int MaxMilestoneLength = 150;

    public Guid SeasonalStageId { get; private set; }

    public string CareType { get; private set; } = string.Empty;

    public CareActionRecurrence Recurrence { get; private set; }

    public int? CycleIntervalDays { get; private set; }

    public string? Milestone { get; private set; }

    public string? Instructions { get; private set; }

    public Guid? DefaultInventoryItemId { get; private set; }

    public decimal? DefaultQuantity { get; private set; }

    public SeasonalStage? SeasonalStage { get; private set; }

    public InventoryItem? DefaultInventoryItem { get; internal set; }

    internal static CareAction Create(
        Guid seasonalStageId,
        string careType,
        CareActionRecurrence recurrence,
        int? cycleIntervalDays,
        string? milestone,
        string? instructions,
        Guid? defaultInventoryItemId,
        decimal? defaultQuantity)
    {
        return new CareAction(
            Guid.NewGuid(),
            seasonalStageId,
            careType,
            recurrence,
            cycleIntervalDays,
            milestone,
            instructions,
            defaultInventoryItemId,
            defaultQuantity);
    }
}
