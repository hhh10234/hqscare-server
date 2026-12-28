using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;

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
        Guid varietyLifecycleId,
        Guid? protocolAdoptionId,
        int appliedLifecycleVersion,
        DateOnly createdDate)
        : base(id)
    {
        CropSeasonId = cropSeasonId;
        VarietyLifecycleId = varietyLifecycleId;
        ProtocolAdoptionId = protocolAdoptionId;
        AppliedLifecycleVersion = appliedLifecycleVersion;
        CreatedDate = createdDate;
    }

    public Guid CropSeasonId { get; private set; }

    public Guid VarietyLifecycleId { get; private set; }

    public Guid? ProtocolAdoptionId { get; private set; }

    public int AppliedLifecycleVersion { get; private set; }

    public DateOnly CreatedDate { get; private set; }

    public CropSeason? CropSeason { get; private set; }

    public VarietyLifecycle? VarietyLifecycle { get; private set; }

    public ProtocolAdoption? ProtocolAdoption { get; private set; }

    public IReadOnlyCollection<CarePlanAdjustment> Adjustments => _adjustments.AsReadOnly();

    internal void ChangeProtocol(VarietyLifecycle target, ProtocolAdoption adoption)
    {
        VarietyLifecycleId = target.Id;
        VarietyLifecycle = target;
        AppliedLifecycleVersion = target.Version;
        ProtocolAdoptionId = adoption.Id;
        ProtocolAdoption = adoption;
    }

    internal static SeasonalCarePlan Create(
        Guid cropSeasonId,
        Guid varietyLifecycleId,
        Guid? protocolAdoptionId,
        int appliedLifecycleVersion,
        DateOnly createdDate)
    {
        var normalizedAdoptionId = protocolAdoptionId is null || protocolAdoptionId.Value == Guid.Empty
            ? null
            : protocolAdoptionId;

        return new SeasonalCarePlan(
            Guid.NewGuid(),
            cropSeasonId,
            varietyLifecycleId,
            normalizedAdoptionId,
            appliedLifecycleVersion,
            createdDate);
    }

    // Preserved with exact 7-parameter signature for legacy reflection callers (e.g. CareTasksControllerTests).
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
            lastTaskVerifiedDate,
            isLegacyNonReceipt: true);

        _adjustments.Add(adjustment);
        return adjustment;
    }

    internal CarePlanAdjustment AddScheduledAdjustment(
        Guid careActionId,
        string originalRule,
        string adjustedRule,
        string reason,
        DateOnly effectiveDate,
        Guid targetCropSeasonStageId,
        int? newCycleIntervalDays = null,
        DateOnly? newOneTimeDate = null,
        DateOnly? lastTaskVerifiedDate = null,
        string baselineRuleSnapshot = "{}",
        CarePlanDeviationClassification deviationClassification = CarePlanDeviationClassification.WithinTolerance,
        CarePlanAdjustmentApprovalStatus approvalStatus = CarePlanAdjustmentApprovalStatus.AutoApproved)
    {
        var adjustment = CarePlanAdjustment.Create(
            Id,
            careActionId,
            originalRule,
            adjustedRule,
            reason,
            effectiveDate,
            newCycleIntervalDays,
            lastTaskVerifiedDate,
            targetCropSeasonStageId,
            newOneTimeDate,
            CarePlanAdjustmentStatus.Pending,
            isLegacyNonReceipt: false,
            baselineRuleSnapshot: baselineRuleSnapshot,
            deviationClassification: deviationClassification,
            approvalStatus: approvalStatus);

        _adjustments.Add(adjustment);
        return adjustment;
    }
}
