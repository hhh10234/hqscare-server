using HQSCare.Domain.Common;

namespace HQSCare.Domain.Entities;

public sealed class SeasonalCarePlan : BaseEntity
{
    private readonly List<CarePlanAdjustment> _adjustments = [];

    private SeasonalCarePlan()
    {
    }

    private SeasonalCarePlan(
        Guid id,
        Guid cropSeasonId,
        int appliedLifecycleVersion,
        DateOnly createdDate)
        : base(id)
    {
        CropSeasonId = cropSeasonId;
        AppliedLifecycleVersion = appliedLifecycleVersion;
        CreatedDate = createdDate;
    }

    public Guid CropSeasonId { get; private set; }

    public int AppliedLifecycleVersion { get; private set; }

    public DateOnly CreatedDate { get; private set; }

    public CropSeason? CropSeason { get; private set; }

    public IReadOnlyCollection<CarePlanAdjustment> Adjustments => _adjustments.AsReadOnly();

    internal static SeasonalCarePlan Create(
        Guid cropSeasonId,
        int appliedLifecycleVersion,
        DateOnly createdDate)
    {
        return new SeasonalCarePlan(
            Guid.NewGuid(),
            cropSeasonId,
            appliedLifecycleVersion,
            createdDate);
    }

    internal CarePlanAdjustment AddAdjustment(
        Guid careActionId,
        string originalRule,
        string adjustedRule,
        string reason,
        DateOnly effectiveDate,
        int? newCycleIntervalDays = null,
        DateOnly? lastTaskVerifiedDate = null)
    {
        var adjustment = CarePlanAdjustment.Create(
            Id,
            careActionId,
            originalRule,
            adjustedRule,
            reason,
            effectiveDate,
            newCycleIntervalDays,
            lastTaskVerifiedDate);

        _adjustments.Add(adjustment);
        return adjustment;
    }
}
