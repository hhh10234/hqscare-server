using HQSCare.Domain.Common;

namespace HQSCare.Domain.Entities;

public sealed class CarePlanAdjustment : BaseEntity
{
    private CarePlanAdjustment()
    {
    }

    private CarePlanAdjustment(
        Guid id,
        Guid seasonalCarePlanId,
        Guid careActionId,
        string originalRule,
        string adjustedRule,
        string reason,
        DateOnly effectiveDate,
        int? newCycleIntervalDays = null,
        DateOnly? lastTaskVerifiedDate = null)
        : base(id)
    {
        SeasonalCarePlanId = seasonalCarePlanId;
        CareActionId = careActionId;
        OriginalRule = originalRule.Trim();
        AdjustedRule = adjustedRule.Trim();
        Reason = reason.Trim();
        EffectiveDate = effectiveDate;
        NewCycleIntervalDays = newCycleIntervalDays;
        LastTaskVerifiedDate = lastTaskVerifiedDate;
    }

    public const int MaxReasonLength = 500;

    public Guid SeasonalCarePlanId { get; private set; }

    public Guid CareActionId { get; private set; }

    public string OriginalRule { get; private set; } = string.Empty;

    public string AdjustedRule { get; private set; } = string.Empty;

    public string Reason { get; private set; } = string.Empty;

    public DateOnly EffectiveDate { get; private set; }

    public int? NewCycleIntervalDays { get; private set; }

    public DateOnly? LastTaskVerifiedDate { get; private set; }

    public SeasonalCarePlan? SeasonalCarePlan { get; private set; }

    public CareAction? CareAction { get; private set; }

    internal static CarePlanAdjustment Create(
        Guid seasonalCarePlanId,
        Guid careActionId,
        string originalRule,
        string adjustedRule,
        string reason,
        DateOnly effectiveDate,
        int? newCycleIntervalDays = null,
        DateOnly? lastTaskVerifiedDate = null)
    {
        return new CarePlanAdjustment(
            Guid.NewGuid(),
            seasonalCarePlanId,
            careActionId,
            originalRule,
            adjustedRule,
            reason,
            effectiveDate,
            newCycleIntervalDays,
            lastTaskVerifiedDate);
    }
}
