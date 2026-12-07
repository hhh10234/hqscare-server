using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Services;

namespace HQSCare.Domain.Entities;

public sealed class CropSeason : BaseEntity
{
    private readonly List<CropSeasonStage> _stages = [];

    private CropSeason()
    {
    }

    private CropSeason(
        Guid id,
        Guid zoneId,
        Guid varietyId,
        Guid currentLifecycleStageId,
        Guid baselineLifecycleId,
        Guid initialSeasonalStageId,
        string seasonName,
        DateOnly startDate,
        DateOnly? endDate)
        : base(id)
    {
        ZoneId = zoneId;
        VarietyId = varietyId;
        CurrentLifecycleStageId = currentLifecycleStageId;
        BaselineLifecycleId = baselineLifecycleId;
        InitialSeasonalStageId = initialSeasonalStageId;
        SeasonName = seasonName.Trim();
        StartDate = startDate;
        EndDate = endDate;
        Status = CropSeasonStatus.Active;
    }

    public const int MaxSeasonNameLength = 150;

    public Guid ZoneId { get; private set; }

    public Guid VarietyId { get; private set; }

    public Guid CurrentLifecycleStageId { get; private set; }

    public Guid BaselineLifecycleId { get; private set; }

    public Guid InitialSeasonalStageId { get; private set; }

    public string SeasonName { get; private set; } = string.Empty;

    public DateOnly StartDate { get; private set; }

    public DateOnly? EndDate { get; private set; }

    public CropSeasonStatus Status { get; private set; } = CropSeasonStatus.Active;

    public byte[] RowVersion { get; private set; } = [];

    public Zone? Zone { get; internal set; }

    public Variety? Variety { get; private set; }

    public LifecycleStage? CurrentLifecycleStage { get; private set; }

    public VarietyLifecycle? BaselineLifecycle { get; internal set; }

    public SeasonalStage? InitialSeasonalStage { get; private set; }

    public SeasonalCarePlan? CarePlan { get; private set; }

    public IReadOnlyCollection<CropSeasonStage> Stages => _stages.AsReadOnly();

    public static Result<CropSeason> Create(
        Guid zoneId,
        Guid varietyId,
        Guid currentLifecycleStageId,
        Guid baselineLifecycleId,
        Guid initialSeasonalStageId,
        string seasonName,
        DateOnly startDate,
        DateOnly? endDate = null,
        VarietyLifecycle? baselineLifecycle = null,
        Zone? zone = null)
    {
        if (zoneId == Guid.Empty)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.ZoneIdRequired", "Zone identifier cannot be empty."));
        }

        if (varietyId == Guid.Empty)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.VarietyIdRequired", "Variety identifier cannot be empty."));
        }

        if (currentLifecycleStageId == Guid.Empty)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.CurrentLifecycleStageIdRequired", "Current lifecycle stage identifier cannot be empty."));
        }

        if (baselineLifecycleId == Guid.Empty)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.BaselineLifecycleIdRequired", "Baseline lifecycle identifier cannot be empty."));
        }

        if (initialSeasonalStageId == Guid.Empty)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.InitialSeasonalStageIdRequired", "Initial seasonal stage identifier cannot be empty."));
        }

        if (string.IsNullOrWhiteSpace(seasonName))
        {
            return Result.Failure<CropSeason>(CropSeasonErrors.SeasonNameRequired);
        }

        if (endDate.HasValue && endDate.Value < startDate)
        {
            return Result.Failure<CropSeason>(CropSeasonErrors.InvalidDates);
        }

        if (baselineLifecycle == null)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.BaselineLifecycleRequired", "Baseline lifecycle is required to validate stage hierarchy."));
        }

        if (zone == null)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.ZoneRequired", "Zone is required to validate orchard boundary."));
        }

        if (baselineLifecycle.Id != baselineLifecycleId)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.BaselineLifecycleMismatch", "Baseline lifecycle identifier does not match."));
        }

        if (baselineLifecycle.VarietyId != varietyId)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.VarietyMismatch", "Baseline lifecycle variety does not match season variety."));
        }

        if (zone.Id != zoneId)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.ZoneMismatch", "Zone identifier does not match."));
        }

        if (baselineLifecycle.Status != ProtocolLifecycleStatus.Published)
        {
            return Result.Failure<CropSeason>(CropSeasonErrors.ProtocolNotPublished);
        }

        var lifecycleStage = baselineLifecycle.Stages.FirstOrDefault(s => s.Id == currentLifecycleStageId);
        if (lifecycleStage == null)
        {
            return Result.Failure<CropSeason>(Error.Validation("CropSeason.LifecycleStageNotFound", "Current lifecycle stage does not belong to the baseline lifecycle."));
        }

        var seasonalStage = lifecycleStage.SeasonalStages.FirstOrDefault(s => s.Id == initialSeasonalStageId);
        if (seasonalStage == null)
        {
            return Result.Failure<CropSeason>(CropSeasonErrors.InitialSeasonalStageMismatch);
        }

        var season = new CropSeason(
            Guid.NewGuid(),
            zoneId,
            varietyId,
            currentLifecycleStageId,
            baselineLifecycleId,
            initialSeasonalStageId,
            seasonName,
            startDate,
            endDate);

        season.Zone = zone;
        season.BaselineLifecycle = baselineLifecycle;

        return Result.Success(season);
    }

    public Result<SeasonalCarePlan> ApplyCarePlan(
        VarietyLifecycle baselineLifecycle,
        DateOnly createdDate,
        IReadOnlyDictionary<Guid, DateOnly>? oneTimeDates = null,
        IReadOnlyDictionary<Guid, DateOnly>? expectedReviewDates = null,
        Guid? protocolAdoptionId = null,
        Guid? assignedOwnerUserId = null)
    {
        if (Status != CropSeasonStatus.Active)
        {
            return Result.Failure<SeasonalCarePlan>(CropSeasonErrors.SeasonNotActive);
        }

        if (CarePlan != null)
        {
            return Result.Failure<SeasonalCarePlan>(CropSeasonErrors.CarePlanAlreadyApplied);
        }

        if (baselineLifecycle == null)
        {
            return Result.Failure<SeasonalCarePlan>(Error.Validation("CropSeason.BaselineLifecycleRequired", "Baseline lifecycle is required to apply care plan."));
        }

        if (baselineLifecycle.Id != BaselineLifecycleId)
        {
            return Result.Failure<SeasonalCarePlan>(Error.Validation("CropSeason.BaselineMismatch", "Baseline lifecycle does not match season baseline."));
        }

        if (baselineLifecycle.Status != ProtocolLifecycleStatus.Published)
        {
            return Result.Failure<SeasonalCarePlan>(CropSeasonErrors.ProtocolNotPublished);
        }

        var currentLifecycleStage = baselineLifecycle.Stages.FirstOrDefault(s => s.Id == CurrentLifecycleStageId);
        if (currentLifecycleStage == null)
        {
            return Result.Failure<SeasonalCarePlan>(Error.Validation("CropSeason.LifecycleStageNotFound", "Current lifecycle stage not found in baseline."));
        }

        if (currentLifecycleStage.SeasonalStages.Count == 0)
        {
            return Result.Failure<SeasonalCarePlan>(VarietyLifecycleErrors.SeasonalStagesRequired);
        }

        var initialSeasonalStage = currentLifecycleStage.SeasonalStages.FirstOrDefault(s => s.Id == InitialSeasonalStageId);
        if (initialSeasonalStage == null)
        {
            return Result.Failure<SeasonalCarePlan>(CropSeasonErrors.InitialSeasonalStageMismatch);
        }

        var oneTimeActions = initialSeasonalStage.CareActions.Where(a => a.Recurrence == CareActionRecurrence.OneTime).ToList();
        foreach (var action in oneTimeActions)
        {
            if (oneTimeDates == null || !oneTimeDates.TryGetValue(action.Id, out var otd))
            {
                return Result.Failure<SeasonalCarePlan>(CropSeasonErrors.OneTimeExpectedDateRequired);
            }

            if (otd < StartDate || (EndDate.HasValue && otd > EndDate.Value))
            {
                return Result.Failure<SeasonalCarePlan>(CropSeasonErrors.InvalidDates);
            }
        }

        if (expectedReviewDates != null)
        {
            foreach (var kvp in expectedReviewDates)
            {
                if (kvp.Value < StartDate || (EndDate.HasValue && kvp.Value > EndDate.Value))
                {
                    return Result.Failure<SeasonalCarePlan>(CropSeasonErrors.InvalidDates);
                }
            }
        }

        Guid? resolvedAdoptionId = protocolAdoptionId is null || protocolAdoptionId.Value == Guid.Empty
            ? null
            : protocolAdoptionId;
        Guid? resolvedOwnerUserId = assignedOwnerUserId is not null && assignedOwnerUserId.Value != Guid.Empty
            ? assignedOwnerUserId
            : Zone?.MemberOrchard?.OwnerId;
        var plan = SeasonalCarePlan.Create(Id, baselineLifecycle.Id, resolvedAdoptionId, baselineLifecycle.Version, createdDate);
        var createdStages = new List<CropSeasonStage>();
        var orderedSeasonalStages = currentLifecycleStage.SeasonalStages.OrderBy(s => s.StageOrder).ToList();
        var orderedStageIds = Enumerable.Range(0, orderedSeasonalStages.Count)
            .Select(_ => Guid.NewGuid())
            .OrderBy(id => id)
            .ToList();

        for (var i = 0; i < orderedSeasonalStages.Count; i++)
        {
            var seasonalStage = orderedSeasonalStages[i];
            var revDate = expectedReviewDates != null && expectedReviewDates.TryGetValue(seasonalStage.Id, out var d)
                ? d
                : (EndDate ?? StartDate.AddDays(30));

            var stage = CropSeasonStage.Create(
                Id,
                seasonalStage.Id,
                seasonalStage.StageOrder,
                seasonalStage.StageName,
                revDate,
                orderedStageIds[i]);

            if (seasonalStage.Id == InitialSeasonalStageId)
            {
                stage.Activate(StartDate);

                foreach (var action in seasonalStage.CareActions)
                {
                    if (action.Recurrence == CareActionRecurrence.Recurring)
                    {
                        stage.AddExpectedCare(
                            action.Id,
                            StartDate,
                            action.EnforcementLevel,
                            resolvedOwnerUserId,
                            action.AllowedToleranceDays);
                    }
                    else if (action.Recurrence == CareActionRecurrence.OneTime)
                    {
                        var otd = oneTimeDates![action.Id];
                        stage.AddExpectedCare(
                            action.Id,
                            otd,
                            action.EnforcementLevel,
                            resolvedOwnerUserId,
                            action.AllowedToleranceDays);
                    }
                }
            }

            createdStages.Add(stage);
        }

        _stages.AddRange(createdStages);
        CarePlan = plan;
        return Result.Success(plan);
    }

    public Result<SeasonalCarePlan> ApplyCarePlan(
        DateOnly createdDate,
        IReadOnlyDictionary<Guid, DateOnly>? oneTimeDates = null,
        IReadOnlyDictionary<Guid, DateOnly>? expectedReviewDates = null)
    {
        if (BaselineLifecycle == null)
        {
            return Result.Failure<SeasonalCarePlan>(Error.Validation("CropSeason.BaselineLifecycleRequired", "Baseline lifecycle is required to apply care plan."));
        }

        return ApplyCarePlan(BaselineLifecycle, createdDate, oneTimeDates, expectedReviewDates);
    }

    public Result<CropSeasonStage> AddStage(
        Guid seasonalStageId,
        int stageOrder,
        string stageName,
        DateOnly expectedReviewDate)
    {
        if (stageOrder <= 0)
        {
            return Result.Failure<CropSeasonStage>(VarietyLifecycleErrors.InvalidStageOrder);
        }

        if (string.IsNullOrWhiteSpace(stageName))
        {
            return Result.Failure<CropSeasonStage>(VarietyLifecycleErrors.StageNameRequired);
        }

        if (_stages.Any(s => s.StageOrder == stageOrder))
        {
            return Result.Failure<CropSeasonStage>(VarietyLifecycleErrors.DuplicateStageOrder);
        }

        if (expectedReviewDate < StartDate || (EndDate.HasValue && expectedReviewDate > EndDate.Value))
        {
            return Result.Failure<CropSeasonStage>(CropSeasonErrors.InvalidDates);
        }

        var stage = CropSeasonStage.Create(
            Id,
            seasonalStageId,
            stageOrder,
            stageName,
            expectedReviewDate);

        _stages.Add(stage);
        return Result.Success(stage);
    }

    public Result<CropSeasonStage> ActivateInitialStage(Guid? initialSeasonalStageId = null, DateOnly? startDate = null)
    {
        if (Status != CropSeasonStatus.Active)
        {
            return Result.Failure<CropSeasonStage>(CropSeasonErrors.SeasonNotActive);
        }

        var targetStageId = initialSeasonalStageId ?? InitialSeasonalStageId;
        var targetDate = startDate ?? StartDate;

        if (targetStageId != InitialSeasonalStageId)
        {
            return Result.Failure<CropSeasonStage>(CropSeasonErrors.InitialSeasonalStageMismatch);
        }

        if (targetDate != StartDate)
        {
            return Result.Failure<CropSeasonStage>(CropSeasonErrors.InvalidDates);
        }

        var stage = _stages.FirstOrDefault(s => s.SeasonalStageId == InitialSeasonalStageId);
        if (stage == null)
        {
            return Result.Failure<CropSeasonStage>(CropSeasonErrors.StageNotFound);
        }

        if (stage.Status == CropSeasonStageStatus.Active)
        {
            return Result.Failure<CropSeasonStage>(CropSeasonErrors.InvalidStageTransition);
        }

        var activeStage = _stages.FirstOrDefault(s => s.Status == CropSeasonStageStatus.Active);
        if (activeStage != null && activeStage.Id != stage.Id)
        {
            return Result.Failure<CropSeasonStage>(CropSeasonErrors.ActiveStageAlreadyExists);
        }

        stage.Activate(StartDate);
        return Result.Success(stage);
    }

    // Legacy non-receipt compatibility overload for pre-UC049 callers (e.g. CropSeasonEntityTests).
    // Enforces all stage/type/date/ordering guards without fabricating an Applied receipt with null AppliedAt.
    public Result<CarePlanAdjustment> AdjustCarePlan(
        Guid careActionId,
        string originalRule,
        string adjustedRule,
        string reason,
        DateOnly effectiveDate,
        int? newCycleIntervalDays = null,
        DateOnly? lastTaskVerifiedDate = null,
        DateOnly? asOfDate = null)
    {
        return AdjustCarePlanCore(
            careActionId,
            originalRule,
            adjustedRule,
            reason,
            effectiveDate,
            asOfDate,
            nowUtc: null,
            newCycleIntervalDays,
            newOneTimeDate: null,
            lastTaskVerifiedDate,
            targetStageId: null,
            baselineLifecycle: null,
            isLegacyNonReceipt: true);
    }

    public Result<CarePlanAdjustment> AdjustCarePlan(
        Guid careActionId,
        string originalRule,
        string adjustedRule,
        string reason,
        DateOnly effectiveDate,
        DateOnly asOfDate,
        DateTimeOffset? nowUtc,
        int? newCycleIntervalDays = null,
        DateOnly? newOneTimeDate = null,
        DateOnly? lastTaskVerifiedDate = null,
        Guid? targetStageId = null,
        VarietyLifecycle? baselineLifecycle = null,
        PhiScheduleBasis? phiBasis = null)
    {
        return AdjustCarePlanCore(
            careActionId,
            originalRule,
            adjustedRule,
            reason,
            effectiveDate,
            asOfDate,
            nowUtc,
            newCycleIntervalDays,
            newOneTimeDate,
            lastTaskVerifiedDate,
            targetStageId,
            baselineLifecycle,
            isLegacyNonReceipt: false,
            phiBasis);
    }

    private Result<CarePlanAdjustment> AdjustCarePlanCore(
        Guid careActionId,
        string originalRule,
        string adjustedRule,
        string reason,
        DateOnly effectiveDate,
        DateOnly? asOfDate,
        DateTimeOffset? nowUtc,
        int? newCycleIntervalDays,
        DateOnly? newOneTimeDate,
        DateOnly? lastTaskVerifiedDate,
        Guid? targetStageId,
        VarietyLifecycle? baselineLifecycle,
        bool isLegacyNonReceipt,
        PhiScheduleBasis? phiBasis = null)
    {
        if (Status != CropSeasonStatus.Active)
        {
            return Result.Failure<CarePlanAdjustment>(CropSeasonErrors.SeasonNotActive);
        }

        if (CarePlan == null)
        {
            return Result.Failure<CarePlanAdjustment>(Error.Validation("CropSeason.NoCarePlan", "Care plan has not been applied to this crop season."));
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result.Failure<CarePlanAdjustment>(CropSeasonErrors.AdjustmentReasonRequired);
        }

        if (reason.Trim().Length > CarePlanAdjustment.MaxReasonLength)
        {
            return Result.Failure<CarePlanAdjustment>(CropSeasonErrors.InvalidAdjustmentPayload);
        }

        if (string.IsNullOrWhiteSpace(adjustedRule) || adjustedRule.Trim().Length > CarePlanAdjustment.MaxRuleLength)
        {
            return Result.Failure<CarePlanAdjustment>(CropSeasonErrors.InvalidAdjustmentPayload);
        }

        if (effectiveDate < StartDate || (EndDate.HasValue && effectiveDate > EndDate.Value))
        {
            return Result.Failure<CarePlanAdjustment>(CropSeasonErrors.InvalidDates);
        }

        var willApplyImmediately = asOfDate.HasValue && asOfDate.Value >= effectiveDate;
        if (!isLegacyNonReceipt && (!nowUtc.HasValue || nowUtc.Value == default))
        {
            return Result.Failure<CarePlanAdjustment>(CropSeasonErrors.AppliedTimestampRequired);
        }

        var activeStage = _stages.FirstOrDefault(s => s.Status == CropSeasonStageStatus.Active);
        if (activeStage == null)
        {
            return Result.Failure<CarePlanAdjustment>(CropSeasonErrors.StageNotFound);
        }

        if (targetStageId.HasValue && (targetStageId.Value == Guid.Empty || targetStageId.Value != activeStage.Id))
        {
            return Result.Failure<CarePlanAdjustment>(CropSeasonErrors.TargetStageMismatch);
        }

        var expectedCare = activeStage.ExpectedCares.FirstOrDefault(e => e.CareActionId == careActionId);
        if (expectedCare == null)
        {
            return Result.Failure<CarePlanAdjustment>(CropSeasonErrors.CareActionNotFound);
        }

        var careActionResult = ResolveAuthoritativeCareAction(activeStage, careActionId, baselineLifecycle);
        if (careActionResult.IsFailure)
        {
            return Result.Failure<CarePlanAdjustment>(careActionResult.Error);
        }

        var payloadValidation = ValidateTypedPayload(
            careActionResult.Value,
            newCycleIntervalDays,
            newOneTimeDate,
            activeStage,
            checkOneTimeBounds: true);
        if (payloadValidation.IsFailure)
        {
            return Result.Failure<CarePlanAdjustment>(payloadValidation.Error);
        }

        var phiError = PhiScheduleRules.AssessChange(
            careActionResult.Value, activeStage, expectedCare, newCycleIntervalDays, newOneTimeDate, lastTaskVerifiedDate, phiBasis);
        if (phiError != Error.None)
        {
            return Result.Failure<CarePlanAdjustment>(phiError);
        }

        var resolvedStageId = activeStage.Id;

        if (CarePlan.Adjustments.Any(a =>
            a.CareActionId == careActionId &&
            a.TargetCropSeasonStageId == resolvedStageId &&
            a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.PendingExceptionReview))
        {
            return Result.Failure<CarePlanAdjustment>(CropSeasonErrors.PendingExceptionAlreadyExists);
        }

        if (CarePlan.Adjustments.Any(a =>
            a.CareActionId == careActionId &&
            a.TargetCropSeasonStageId == resolvedStageId &&
            a.ApprovalStatus != CarePlanAdjustmentApprovalStatus.Rejected &&
            a.EffectiveDate == effectiveDate))
        {
            return Result.Failure<CarePlanAdjustment>(CropSeasonErrors.AdjustmentAlreadyExistsForDate);
        }

        if (CarePlan.Adjustments.Any(a =>
            a.CareActionId == careActionId &&
            a.TargetCropSeasonStageId == resolvedStageId &&
            a.ApprovalStatus != CarePlanAdjustmentApprovalStatus.Rejected &&
            a.Status == CarePlanAdjustmentStatus.Failed &&
            a.EffectiveDate <= effectiveDate))
        {
            return Result.Failure<CarePlanAdjustment>(CropSeasonErrors.AdjustmentChainBlocked);
        }

        if (CarePlan.Adjustments.Any(a =>
            a.CareActionId == careActionId &&
            a.TargetCropSeasonStageId == resolvedStageId &&
            a.ApprovalStatus != CarePlanAdjustmentApprovalStatus.Rejected &&
            (a.Status == CarePlanAdjustmentStatus.Applied || a.LegacyScheduleApplied) &&
            a.EffectiveDate >= effectiveDate))
        {
            return Result.Failure<CarePlanAdjustment>(CropSeasonErrors.BackdatedAdjustmentConflict);
        }

        var evaluation = isLegacyNonReceipt
            ? new ProtocolDeviationEvaluation(CarePlanDeviationClassification.WithinTolerance, CarePlanAdjustmentApprovalStatus.AutoApproved, "{}")
            : ProtocolDeviationEvaluator.Evaluate(careActionResult.Value, expectedCare, newCycleIntervalDays, newOneTimeDate);

        var requiresExceptionReview = evaluation.ApprovalStatus == CarePlanAdjustmentApprovalStatus.PendingExceptionReview;

        List<CarePlanAdjustment>? olderDuePending = null;
        if (willApplyImmediately && !requiresExceptionReview)
        {
            olderDuePending = CarePlan.Adjustments
                .Where(a => a.CareActionId == careActionId
                         && a.TargetCropSeasonStageId == resolvedStageId
                         && a.Status == CarePlanAdjustmentStatus.Pending
                         && (a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.AutoApproved
                             || a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.ApprovedException)
                         && a.IsLegacyNonReceipt == isLegacyNonReceipt
                         && !a.LegacyScheduleApplied
                         && a.EffectiveDate < effectiveDate)
                .OrderBy(a => a.EffectiveDate)
                .ThenBy(a => a.Id)
                .ToList();

            if (olderDuePending.Count > 50)
            {
                return Result.Failure<CarePlanAdjustment>(CropSeasonErrors.AdjustmentBacklogPending);
            }

            foreach (var pending in olderDuePending)
            {
                var pendingValidation = ValidateTypedPayload(
                    careActionResult.Value,
                    pending.NewCycleIntervalDays,
                    pending.NewOneTimeDate,
                    activeStage,
                    checkOneTimeBounds: false);
                if (pendingValidation.IsFailure)
                {
                    return Result.Failure<CarePlanAdjustment>(pendingValidation.Error);
                }
            }

            foreach (var pending in olderDuePending)
            {
                var drainResult = ApplySingleAdjustmentCore(
                    activeStage,
                    pending,
                    careActionResult.Value,
                    lastTaskVerifiedDate,
                    useOverrideEvenIfNull: !isLegacyNonReceipt,
                    nowUtc,
                    isLegacyNonReceipt,
                    phiBasis);
                if (drainResult.IsFailure)
                {
                    return Result.Failure<CarePlanAdjustment>(drainResult.Error);
                }
            }
        }

        CarePlanAdjustment adjustment;
        if (isLegacyNonReceipt)
        {
            adjustment = CarePlan.AddAdjustment(
                careActionId,
                originalRule,
                adjustedRule,
                reason,
                effectiveDate,
                newCycleIntervalDays,
                lastTaskVerifiedDate);
            adjustment.AssignLegacyTargetStage(resolvedStageId);
        }
        else
        {
            adjustment = CarePlan.AddScheduledAdjustment(
                careActionId,
                originalRule,
                adjustedRule,
                reason,
                effectiveDate,
                resolvedStageId,
                newCycleIntervalDays,
                newOneTimeDate,
                lastTaskVerifiedDate,
                evaluation.BaselineRuleSnapshotJson,
                evaluation.Classification,
                evaluation.ApprovalStatus);
        }

        if (requiresExceptionReview)
        {
            expectedCare.MarkExceptionPending();
            return Result.Success(adjustment);
        }

        if (willApplyImmediately)
        {
            var applyResult = ApplySingleAdjustmentCore(
                activeStage,
                adjustment,
                careActionResult.Value,
                lastTaskVerifiedDate,
                useOverrideEvenIfNull: !isLegacyNonReceipt,
                nowUtc,
                isLegacyNonReceipt,
                phiBasis);
            if (applyResult.IsFailure)
            {
                return Result.Failure<CarePlanAdjustment>(applyResult.Error);
            }
        }

        return Result.Success(adjustment);
    }

    // Legacy non-receipt compatibility overload for pre-UC049 callers (e.g. CropSeasonEntityTests).
    public Result ApplyEffectiveAdjustment(
        Guid adjustmentId,
        DateOnly asOfDate,
        DateOnly? lastTaskVerifiedDate = null)
    {
        return ApplyEffectiveAdjustmentCore(
            adjustmentId,
            asOfDate,
            nowUtc: null,
            lastTaskVerifiedDate,
            baselineLifecycle: null,
            isLegacyNonReceipt: true);
    }

    public Result ApplyEffectiveAdjustment(
        Guid adjustmentId,
        DateOnly asOfDate,
        DateTimeOffset? nowUtc,
        DateOnly? lastTaskVerifiedDate = null,
        VarietyLifecycle? baselineLifecycle = null,
        PhiScheduleBasis? phiBasis = null)
    {
        return ApplyEffectiveAdjustmentCore(
            adjustmentId,
            asOfDate,
            nowUtc,
            lastTaskVerifiedDate,
            baselineLifecycle,
            isLegacyNonReceipt: false,
            phiBasis);
    }

    private Result ApplyEffectiveAdjustmentCore(
        Guid adjustmentId,
        DateOnly asOfDate,
        DateTimeOffset? nowUtc,
        DateOnly? lastTaskVerifiedDate,
        VarietyLifecycle? baselineLifecycle,
        bool isLegacyNonReceipt,
        PhiScheduleBasis? phiBasis = null)
    {
        if (Status != CropSeasonStatus.Active)
        {
            return Result.Failure(CropSeasonErrors.SeasonNotActive);
        }

        if (CarePlan == null)
        {
            return Result.Failure(Error.Validation("CropSeason.NoCarePlan", "Care plan has not been applied to this crop season."));
        }

        var adjustment = CarePlan.Adjustments.FirstOrDefault(a => a.Id == adjustmentId);
        if (adjustment == null)
        {
            return Result.Failure(Error.NotFound("CropSeason.AdjustmentNotFound", "Adjustment not found in care plan."));
        }

        if (adjustment.Status == CarePlanAdjustmentStatus.Applied || adjustment.Status == CarePlanAdjustmentStatus.Superseded)
        {
            return Result.Success();
        }

        if (adjustment.Status == CarePlanAdjustmentStatus.Failed)
        {
            return Result.Failure(CropSeasonErrors.AdjustmentChainBlocked);
        }

        if (isLegacyNonReceipt && !adjustment.IsLegacyNonReceipt)
        {
            return Result.Failure(CropSeasonErrors.AppliedTimestampRequired);
        }

        if (!isLegacyNonReceipt && adjustment.IsLegacyNonReceipt)
        {
            return Result.Failure(CropSeasonErrors.InvalidAdjustmentStatusTransition);
        }

        if (adjustment.LegacyScheduleApplied)
        {
            return Result.Success();
        }

        if (asOfDate < adjustment.EffectiveDate)
        {
            return Result.Success();
        }

        if (!isLegacyNonReceipt && (!nowUtc.HasValue || nowUtc.Value == default))
        {
            return Result.Failure(CropSeasonErrors.AppliedTimestampRequired);
        }

        var activeStage = _stages.FirstOrDefault(s => s.Status == CropSeasonStageStatus.Active);
        if (activeStage == null)
        {
            return Result.Failure(CropSeasonErrors.StageNotFound);
        }

        if (adjustment.TargetCropSeasonStageId == Guid.Empty)
        {
            return Result.Failure(CropSeasonErrors.TargetStageMismatch);
        }

        if (adjustment.TargetCropSeasonStageId != activeStage.Id)
        {
            return isLegacyNonReceipt
                ? Result.Success()
                : adjustment.MarkSuperseded("Target stage is no longer active");
        }

        if (adjustment.ApprovalStatus is not (CarePlanAdjustmentApprovalStatus.AutoApproved or CarePlanAdjustmentApprovalStatus.ApprovedException))
        {
            return Result.Failure(CropSeasonErrors.InvalidAdjustmentStatusTransition);
        }

        var hasFailedPredecessor = CarePlan.Adjustments.Any(a =>
            a.TargetCropSeasonStageId == adjustment.TargetCropSeasonStageId &&
            a.CareActionId == adjustment.CareActionId &&
            a.Status == CarePlanAdjustmentStatus.Failed &&
            a.EffectiveDate <= adjustment.EffectiveDate);
        if (hasFailedPredecessor)
        {
            return Result.Failure(CropSeasonErrors.AdjustmentChainBlocked);
        }

        var hasOlderDuePending = CarePlan.Adjustments.Any(a =>
            a.Id != adjustment.Id &&
            a.TargetCropSeasonStageId == adjustment.TargetCropSeasonStageId &&
            a.CareActionId == adjustment.CareActionId &&
            a.Status == CarePlanAdjustmentStatus.Pending &&
            (a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.AutoApproved
             || a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.ApprovedException) &&
            a.IsLegacyNonReceipt == isLegacyNonReceipt &&
            !a.LegacyScheduleApplied &&
            a.EffectiveDate <= asOfDate &&
            (a.EffectiveDate < adjustment.EffectiveDate ||
             (a.EffectiveDate == adjustment.EffectiveDate && a.Id.CompareTo(adjustment.Id) < 0)));
        if (hasOlderDuePending)
        {
            return Result.Failure(CropSeasonErrors.AdjustmentOrderViolation);
        }

        var expectedCare = activeStage.ExpectedCares.FirstOrDefault(e => e.CareActionId == adjustment.CareActionId);
        if (expectedCare == null)
        {
            return Result.Failure(CropSeasonErrors.CareActionNotFound);
        }

        var careActionResult = ResolveAuthoritativeCareAction(activeStage, adjustment.CareActionId, baselineLifecycle);
        if (careActionResult.IsFailure)
        {
            return Result.Failure(careActionResult.Error);
        }

        return ApplySingleAdjustmentCore(
            activeStage,
            adjustment,
            careActionResult.Value,
            lastTaskVerifiedDate,
            useOverrideEvenIfNull: !isLegacyNonReceipt,
            nowUtc,
            isLegacyNonReceipt,
            phiBasis);
    }

    // Legacy non-receipt compatibility overload for pre-UC049 callers (e.g. CropSeasonEntityTests).
    public Result ApplyEffectiveAdjustments(
        DateOnly asOfDate,
        DateOnly? lastTaskVerifiedDate = null,
        Guid? careActionId = null)
    {
        if (lastTaskVerifiedDate.HasValue && !careActionId.HasValue)
        {
            return Result.Failure(CropSeasonErrors.InvalidAdjustmentPayload);
        }

        IReadOnlyDictionary<Guid, DateOnly>? anchorMap = lastTaskVerifiedDate.HasValue && careActionId.HasValue
            ? new Dictionary<Guid, DateOnly> { [careActionId.Value] = lastTaskVerifiedDate.Value }
            : null;

        return ApplyEffectiveAdjustmentsCore(
            asOfDate,
            nowUtc: null,
            anchorMap,
            careActionId,
            baselineLifecycle: null,
            isLegacyNonReceipt: true);
    }

    public Result ApplyEffectiveAdjustments(
        DateOnly asOfDate,
        DateTimeOffset? nowUtc,
        IReadOnlyDictionary<Guid, DateOnly>? lastTaskVerifiedDatesByAction = null,
        Guid? careActionId = null,
        VarietyLifecycle? baselineLifecycle = null)
    {
        return ApplyEffectiveAdjustmentsCore(
            asOfDate,
            nowUtc,
            lastTaskVerifiedDatesByAction,
            careActionId,
            baselineLifecycle,
            isLegacyNonReceipt: false);
    }

    public Result ApplyEffectiveAdjustments(
        DateOnly asOfDate,
        DateTimeOffset? nowUtc,
        DateOnly? lastTaskVerifiedDate,
        Guid? careActionId,
        VarietyLifecycle? baselineLifecycle = null)
    {
        if (lastTaskVerifiedDate.HasValue && !careActionId.HasValue)
        {
            return Result.Failure(CropSeasonErrors.InvalidAdjustmentPayload);
        }

        IReadOnlyDictionary<Guid, DateOnly>? anchorMap = lastTaskVerifiedDate.HasValue && careActionId.HasValue
            ? new Dictionary<Guid, DateOnly> { [careActionId.Value] = lastTaskVerifiedDate.Value }
            : null;

        return ApplyEffectiveAdjustmentsCore(
            asOfDate,
            nowUtc,
            anchorMap,
            careActionId,
            baselineLifecycle,
            isLegacyNonReceipt: false);
    }

    private Result ApplyEffectiveAdjustmentsCore(
        DateOnly asOfDate,
        DateTimeOffset? nowUtc,
        IReadOnlyDictionary<Guid, DateOnly>? lastTaskVerifiedDatesByAction,
        Guid? careActionId,
        VarietyLifecycle? baselineLifecycle,
        bool isLegacyNonReceipt,
        PhiScheduleBasis? phiBasis = null)
    {
        if (Status != CropSeasonStatus.Active)
        {
            return Result.Failure(CropSeasonErrors.SeasonNotActive);
        }

        if (CarePlan == null)
        {
            return Result.Failure(Error.Validation("CropSeason.NoCarePlan", "Care plan has not been applied to this crop season."));
        }

        if (!isLegacyNonReceipt && (!nowUtc.HasValue || nowUtc.Value == default))
        {
            return Result.Failure(CropSeasonErrors.AppliedTimestampRequired);
        }

        var activeStage = _stages.FirstOrDefault(s => s.Status == CropSeasonStageStatus.Active);
        if (activeStage == null)
        {
            return Result.Failure(CropSeasonErrors.StageNotFound);
        }

        var duePending = CarePlan.Adjustments
            .Where(a => a.Status == CarePlanAdjustmentStatus.Pending
                     && (a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.AutoApproved
                         || a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.ApprovedException)
                     && a.IsLegacyNonReceipt == isLegacyNonReceipt
                     && !a.LegacyScheduleApplied
                     && (!careActionId.HasValue || a.CareActionId == careActionId.Value)
                     && a.EffectiveDate <= asOfDate)
            .OrderBy(a => a.EffectiveDate)
            .ThenBy(a => a.Id)
            .ToList();

        if (duePending.Count == 0)
        {
            return Result.Success();
        }

        if (duePending.Any(a => a.TargetCropSeasonStageId == Guid.Empty))
        {
            return Result.Failure(CropSeasonErrors.TargetStageMismatch);
        }

        var nonActiveStagePending = duePending
            .Where(a => a.TargetCropSeasonStageId != activeStage.Id)
            .ToList();

        var activeStageGroups = duePending
            .Where(a => a.TargetCropSeasonStageId == activeStage.Id)
            .GroupBy(a => a.CareActionId)
            .ToList();

        var unblockedToApply = new List<(CarePlanAdjustment Adjustment, CareAction Action)>();
        var blockedCount = 0;

        foreach (var group in activeStageGroups)
        {
            var actionId = group.Key;
            var failedDates = CarePlan.Adjustments
                .Where(a => a.TargetCropSeasonStageId == activeStage.Id
                         && a.CareActionId == actionId
                         && a.Status == CarePlanAdjustmentStatus.Failed)
                .Select(a => a.EffectiveDate)
                .ToList();

            var earliestFailedDate = failedDates.Count > 0 ? failedDates.Min() : (DateOnly?)null;

            var unblockedInGroup = new List<CarePlanAdjustment>();
            foreach (var adj in group)
            {
                if (earliestFailedDate.HasValue && adj.EffectiveDate >= earliestFailedDate.Value)
                {
                    blockedCount++;
                    continue;
                }

                unblockedInGroup.Add(adj);
            }

            if (unblockedInGroup.Count == 0)
            {
                continue;
            }

            var expectedCare = activeStage.ExpectedCares.FirstOrDefault(e => e.CareActionId == actionId);
            if (expectedCare == null)
            {
                return Result.Failure(CropSeasonErrors.CareActionNotFound);
            }

            var careActionResult = ResolveAuthoritativeCareAction(activeStage, actionId, baselineLifecycle);
            if (careActionResult.IsFailure)
            {
                return Result.Failure(careActionResult.Error);
            }

            foreach (var adj in unblockedInGroup)
            {
                var payloadValidation = ValidateTypedPayload(
                    careActionResult.Value,
                    adj.NewCycleIntervalDays,
                    adj.NewOneTimeDate,
                    activeStage,
                    checkOneTimeBounds: false);
                if (payloadValidation.IsFailure)
                {
                    return Result.Failure(payloadValidation.Error);
                }

                unblockedToApply.Add((adj, careActionResult.Value));
            }
        }

        var processedCount = 0;

        if (!isLegacyNonReceipt)
        {
            foreach (var stale in nonActiveStagePending)
            {
                var supersedeResult = stale.MarkSuperseded("Target stage is no longer active");
                if (supersedeResult.IsFailure)
                {
                    return supersedeResult;
                }

                processedCount++;
            }
        }

        foreach (var (adj, action) in unblockedToApply)
        {
            DateOnly? verifiedDate = null;
            var useOverrideEvenIfNull = !isLegacyNonReceipt;
            if (lastTaskVerifiedDatesByAction != null)
            {
                useOverrideEvenIfNull = true;
                if (lastTaskVerifiedDatesByAction.TryGetValue(adj.CareActionId, out var mappedDate))
                {
                    verifiedDate = mappedDate;
                }
            }

            var applyResult = ApplySingleAdjustmentCore(
                activeStage,
                adj,
                action,
                verifiedDate,
                useOverrideEvenIfNull,
                nowUtc,
                isLegacyNonReceipt,
                phiBasis);
            if (applyResult.IsFailure)
            {
                return applyResult;
            }

            processedCount++;
        }

        if (blockedCount > 0 && processedCount == 0)
        {
            return Result.Failure(CropSeasonErrors.AdjustmentChainBlocked);
        }

        return Result.Success();
    }

    public Result HoldAdjustmentForPhi(Guid adjustmentId, Error phiError)
    {
        if (!PhiScheduleRules.IsDenial(phiError))
        {
            return Result.Failure(CropSeasonErrors.InvalidAdjustmentPayload);
        }

        var hold = SupersedePendingAdjustment(adjustmentId, phiError.Code);
        if (hold.IsSuccess && CarePlan?.Adjustments.SingleOrDefault(a => a.Id == adjustmentId) is
            { ApprovalStatus: CarePlanAdjustmentApprovalStatus.ApprovedException } adjustment)
        {
            var expected = _stages.FirstOrDefault(stage => stage.Id == adjustment.TargetCropSeasonStageId)?.ExpectedCares
                .FirstOrDefault(care => care.CareActionId == adjustment.CareActionId);
            expected?.HoldApprovedException();
        }

        return hold;
    }

    public Result SupersedePendingAdjustment(Guid adjustmentId, string reason)
    {
        if (CarePlan == null)
        {
            return Result.Failure(Error.Validation("CropSeason.NoCarePlan", "Care plan has not been applied to this crop season."));
        }

        var adjustment = CarePlan.Adjustments.FirstOrDefault(a => a.Id == adjustmentId);
        if (adjustment == null)
        {
            return Result.Failure(Error.NotFound("CropSeason.AdjustmentNotFound", "Adjustment not found in care plan."));
        }

        if (adjustment.Status == CarePlanAdjustmentStatus.Superseded)
        {
            return Result.Success();
        }

        return adjustment.MarkSuperseded(reason);
    }

    private Result<CareAction> ResolveAuthoritativeCareAction(
        CropSeasonStage activeStage,
        Guid careActionId,
        VarietyLifecycle? baselineLifecycle)
    {
        var lifecycle = baselineLifecycle ?? BaselineLifecycle;
        if (lifecycle == null)
        {
            return Result.Failure<CareAction>(Error.Validation("CropSeason.BaselineLifecycleRequired", "Baseline lifecycle is required to validate care action recurrence."));
        }

        if (lifecycle.Id != BaselineLifecycleId)
        {
            return Result.Failure<CareAction>(Error.Validation("CropSeason.BaselineLifecycleMismatch", "Baseline lifecycle identifier does not match."));
        }

        var currentLifecycleStage = lifecycle.Stages.FirstOrDefault(s => s.Id == CurrentLifecycleStageId);
        if (currentLifecycleStage == null)
        {
            return Result.Failure<CareAction>(CropSeasonErrors.LifecycleStageNotFound);
        }

        var seasonalStage = currentLifecycleStage.SeasonalStages.FirstOrDefault(s => s.Id == activeStage.SeasonalStageId);
        if (seasonalStage == null)
        {
            return Result.Failure<CareAction>(Error.Validation("CropSeason.SeasonalStageNotFound", "Seasonal stage does not belong to the baseline lifecycle."));
        }

        var careAction = seasonalStage.CareActions.FirstOrDefault(a => a.Id == careActionId);
        if (careAction == null)
        {
            return Result.Failure<CareAction>(CropSeasonErrors.CareActionNotFound);
        }

        return Result.Success(careAction);
    }

    private Result ValidateTypedPayload(
        CareAction careAction,
        int? newCycleIntervalDays,
        DateOnly? newOneTimeDate,
        CropSeasonStage activeStage,
        bool checkOneTimeBounds)
    {
        if (newCycleIntervalDays.HasValue && newOneTimeDate.HasValue)
        {
            return Result.Failure(CropSeasonErrors.InvalidAdjustmentPayload);
        }

        if (careAction.Recurrence == CareActionRecurrence.Recurring)
        {
            if (newOneTimeDate.HasValue)
            {
                return Result.Failure(CropSeasonErrors.OneTimeDateNotAllowedForRecurring);
            }

            if (newCycleIntervalDays.HasValue && newCycleIntervalDays.Value <= 0)
            {
                return Result.Failure(CropSeasonErrors.InvalidCycleIntervalDays);
            }

            return Result.Success();
        }

        if (careAction.Recurrence == CareActionRecurrence.OneTime)
        {
            if (newCycleIntervalDays.HasValue)
            {
                return Result.Failure(CropSeasonErrors.CycleIntervalNotAllowedForOneTime);
            }

            if (checkOneTimeBounds && newOneTimeDate.HasValue)
            {
                if ((activeStage.StartDate.HasValue && newOneTimeDate.Value < activeStage.StartDate.Value) ||
                    (EndDate.HasValue && newOneTimeDate.Value > EndDate.Value))
                {
                    return Result.Failure(CropSeasonErrors.InvalidDates);
                }
            }

            return Result.Success();
        }

        return Result.Failure(CropSeasonErrors.InvalidAdjustmentPayload);
    }

    private Result ApplySingleAdjustmentCore(
        CropSeasonStage activeStage,
        CarePlanAdjustment adjustment,
        CareAction careAction,
        DateOnly? verifiedDateOverride,
        bool useOverrideEvenIfNull,
        DateTimeOffset? nowUtc,
        bool isLegacyNonReceipt,
        PhiScheduleBasis? phiBasis = null)
    {
        if (adjustment.TargetCropSeasonStageId == Guid.Empty)
        {
            return Result.Failure(CropSeasonErrors.TargetStageMismatch);
        }

        if (adjustment.TargetCropSeasonStageId != activeStage.Id)
        {
            return isLegacyNonReceipt
                ? Result.Success()
                : adjustment.MarkSuperseded("Target stage is no longer active");
        }

        var expectedCare = activeStage.ExpectedCares.FirstOrDefault(e => e.CareActionId == adjustment.CareActionId);
        if (expectedCare == null)
        {
            return Result.Failure(CropSeasonErrors.CareActionNotFound);
        }

        var payloadValidation = ValidateTypedPayload(
            careAction,
            adjustment.NewCycleIntervalDays,
            adjustment.NewOneTimeDate,
            activeStage,
            checkOneTimeBounds: false);
        if (payloadValidation.IsFailure)
        {
            return payloadValidation;
        }

        var verifiedDate = !isLegacyNonReceipt || useOverrideEvenIfNull
            ? verifiedDateOverride
            : verifiedDateOverride ?? adjustment.LastTaskVerifiedDate;
        var phiError = PhiScheduleRules.AssessChange(
            careAction, activeStage, expectedCare, adjustment.NewCycleIntervalDays, adjustment.NewOneTimeDate, verifiedDate, phiBasis);
        if (phiError != Error.None)
        {
            return Result.Failure(phiError);
        }

        if (careAction.Recurrence == CareActionRecurrence.OneTime && adjustment.NewOneTimeDate.HasValue)
        {
            var newDate = adjustment.NewOneTimeDate.Value;
            if ((activeStage.StartDate.HasValue && newDate < activeStage.StartDate.Value) ||
                (EndDate.HasValue && newDate > EndDate.Value))
            {
                return isLegacyNonReceipt
                    ? Result.Success()
                    : adjustment.MarkSuperseded("OneTime date out of active season bounds");
            }

            if (!isLegacyNonReceipt && (!nowUtc.HasValue || nowUtc.Value == default))
            {
                return Result.Failure(CropSeasonErrors.AppliedTimestampRequired);
            }

            activeStage.UpdateExpectedCareDate(adjustment.CareActionId, newDate, careAction.AllowedToleranceDays);
            if (adjustment.ApprovalStatus == CarePlanAdjustmentApprovalStatus.ApprovedException)
            {
                expectedCare.MarkExceptionApproved();
            }

            if (isLegacyNonReceipt)
            {
                adjustment.MarkLegacyScheduleApplied();
                return Result.Success();
            }

            return adjustment.MarkApplied(newDate, null, nowUtc!.Value);
        }

        if (careAction.Recurrence == CareActionRecurrence.Recurring && adjustment.NewCycleIntervalDays.HasValue)
        {
            if (!isLegacyNonReceipt && (!nowUtc.HasValue || nowUtc.Value == default))
            {
                return Result.Failure(CropSeasonErrors.AppliedTimestampRequired);
            }

            var recalculatedDate = PhiScheduleRules.ProposedDate(
                activeStage, expectedCare, adjustment.NewCycleIntervalDays, adjustment.NewOneTimeDate, verifiedDate);

            activeStage.UpdateExpectedCareDate(adjustment.CareActionId, recalculatedDate, careAction.AllowedToleranceDays);
            if (adjustment.ApprovalStatus == CarePlanAdjustmentApprovalStatus.ApprovedException)
            {
                expectedCare.MarkExceptionApproved();
            }

            if (isLegacyNonReceipt)
            {
                adjustment.MarkLegacyScheduleApplied();
                return Result.Success();
            }

            return adjustment.MarkApplied(recalculatedDate, verifiedDate, nowUtc!.Value);
        }

        // Instructions-only: retain current ExpectedCare.ExpectedDate
        if (!isLegacyNonReceipt && (!nowUtc.HasValue || nowUtc.Value == default))
        {
            return Result.Failure(CropSeasonErrors.AppliedTimestampRequired);
        }

        var retainedDate = expectedCare.ExpectedDate;
        if (adjustment.ApprovalStatus == CarePlanAdjustmentApprovalStatus.ApprovedException)
        {
            expectedCare.MarkExceptionApproved();
        }
        if (isLegacyNonReceipt)
        {
            adjustment.MarkLegacyScheduleApplied();
            return Result.Success();
        }

        return adjustment.MarkApplied(retainedDate, null, nowUtc!.Value);
    }

    public Result<StageReview> ReviewStageTransition(
        Guid cropSeasonStageId,
        DateOnly reviewDate,
        string observations,
        StageReviewDecision decision,
        string? reason,
        DateOnly? nextReviewDate,
        bool allTasksFinishedOrCancelled,
        VarietyLifecycle? baselineLifecycle = null,
        IReadOnlyDictionary<Guid, DateOnly>? nextStageOneTimeDates = null)
    {
        if (Status != CropSeasonStatus.Active)
        {
            return Result.Failure<StageReview>(CropSeasonErrors.SeasonNotActive);
        }

        var currentStage = _stages.FirstOrDefault(s => s.Id == cropSeasonStageId);
        if (currentStage == null)
        {
            return Result.Failure<StageReview>(CropSeasonErrors.StageNotFound);
        }

        if (currentStage.Status != CropSeasonStageStatus.Active)
        {
            return Result.Failure<StageReview>(CropSeasonErrors.InvalidStageTransition);
        }

        if (!currentStage.StartDate.HasValue || reviewDate < currentStage.StartDate.Value || (EndDate.HasValue && reviewDate > EndDate.Value))
        {
            return Result.Failure<StageReview>(CropSeasonErrors.InvalidDates);
        }

        if (string.IsNullOrWhiteSpace(observations))
        {
            return Result.Failure<StageReview>(CropSeasonErrors.ObservationsRequired);
        }

        if (decision == StageReviewDecision.Keep)
        {
            if (string.IsNullOrWhiteSpace(reason) || !nextReviewDate.HasValue || nextReviewDate.Value <= reviewDate)
            {
                return Result.Failure<StageReview>(CropSeasonErrors.KeepReviewRequiresReasonAndNextDate);
            }

            if (EndDate.HasValue && nextReviewDate.Value > EndDate.Value)
            {
                return Result.Failure<StageReview>(CropSeasonErrors.InvalidDates);
            }

            var keepReview = currentStage.AddReview(
                reviewDate,
                observations,
                decision,
                reason,
                nextReviewDate);

            return Result.Success(keepReview);
        }

        if (decision == StageReviewDecision.Transition)
        {
            if (!allTasksFinishedOrCancelled)
            {
                return Result.Failure<StageReview>(CropSeasonErrors.UnfinishedTasksRemain);
            }

            var hasUnresolvedMandatory = currentStage.ExpectedCares.Any(ec =>
                ec.EnforcementLevel == CareEnforcementLevel.Mandatory
                && ec.DueWindowStart <= reviewDate
                && ec.ComplianceStatus is not (ExpectedCareComplianceStatus.Verified or ExpectedCareComplianceStatus.ExceptionApproved));
            if (hasUnresolvedMandatory)
            {
                return Result.Failure<StageReview>(CropSeasonErrors.UnresolvedMandatoryObligations);
            }

            var nextStage = _stages
                .Where(s => s.StageOrder > currentStage.StageOrder && s.Status == CropSeasonStageStatus.NotStarted)
                .OrderBy(s => s.StageOrder)
                .FirstOrDefault();

            if (nextStage == null)
            {
                return Result.Failure<StageReview>(CropSeasonErrors.InvalidStageTransition);
            }

            var lifecycle = baselineLifecycle ?? BaselineLifecycle;
            if (lifecycle == null)
            {
                return Result.Failure<StageReview>(CropSeasonErrors.BaselineLifecycleRequired);
            }

            if (lifecycle.Id != BaselineLifecycleId)
            {
                return Result.Failure<StageReview>(CropSeasonErrors.BaselineLifecycleMismatch);
            }

            var currentLifecycleStage = lifecycle.Stages.FirstOrDefault(s => s.Id == CurrentLifecycleStageId);
            if (currentLifecycleStage == null)
            {
                return Result.Failure<StageReview>(CropSeasonErrors.LifecycleStageNotFound);
            }

            var nextSeasonalStage = currentLifecycleStage.SeasonalStages.FirstOrDefault(s => s.Id == nextStage.SeasonalStageId);
            if (nextSeasonalStage == null)
            {
                return Result.Failure<StageReview>(CropSeasonErrors.SeasonalStageNotFound);
            }

            var oneTimeActions = nextSeasonalStage.CareActions.Where(a => a.Recurrence == CareActionRecurrence.OneTime).ToList();
            foreach (var action in oneTimeActions)
            {
                if (nextStageOneTimeDates == null || !nextStageOneTimeDates.TryGetValue(action.Id, out var otd))
                {
                    return Result.Failure<StageReview>(CropSeasonErrors.OneTimeExpectedDateRequired);
                }

                if (otd < reviewDate || (EndDate.HasValue && otd > EndDate.Value))
                {
                    return Result.Failure<StageReview>(CropSeasonErrors.InvalidDates);
                }
            }

            currentStage.Close(reviewDate);
            nextStage.Activate(reviewDate);

            var assignedOwnerUserId = currentStage.ExpectedCares
                .Select(e => e.AssignedOwnerUserId)
                .FirstOrDefault(id => id.HasValue && id.Value != Guid.Empty);
            if (!assignedOwnerUserId.HasValue || assignedOwnerUserId.Value == Guid.Empty)
            {
                assignedOwnerUserId = Zone?.MemberOrchard?.OwnerId;
            }

            foreach (var action in nextSeasonalStage.CareActions)
            {
                if (action.Recurrence == CareActionRecurrence.Recurring)
                {
                    nextStage.AddExpectedCare(
                        action.Id,
                        reviewDate,
                        action.EnforcementLevel,
                        assignedOwnerUserId,
                        action.AllowedToleranceDays);
                }
                else if (action.Recurrence == CareActionRecurrence.OneTime)
                {
                    var otd = nextStageOneTimeDates![action.Id];
                    nextStage.AddExpectedCare(
                        action.Id,
                        otd,
                        action.EnforcementLevel,
                        assignedOwnerUserId,
                        action.AllowedToleranceDays);
                }
            }

            var transitionReview = currentStage.AddReview(
                reviewDate,
                observations,
                decision,
                reason,
                nextReviewDate);

            return Result.Success(transitionReview);
        }

        return Result.Failure<StageReview>(CropSeasonErrors.InvalidStageTransition);
    }

    public Result CloseSeason(DateOnly endDate, bool allTasksFinishedOrCancelled)
    {
        if (Status != CropSeasonStatus.Active)
        {
            return Result.Failure(CropSeasonErrors.SeasonNotActive);
        }

        if (endDate < StartDate)
        {
            return Result.Failure(CropSeasonErrors.InvalidDates);
        }

        if (!allTasksFinishedOrCancelled)
        {
            return Result.Failure(CropSeasonErrors.UnfinishedTasksRemain);
        }

        var hasUnresolvedMandatory = _stages
            .Where(s => s.Status is CropSeasonStageStatus.Active or CropSeasonStageStatus.Closed)
            .SelectMany(s => s.ExpectedCares)
            .Any(ec =>
                ec.EnforcementLevel == CareEnforcementLevel.Mandatory
                && ec.DueWindowStart <= endDate
                && ec.ComplianceStatus is not (ExpectedCareComplianceStatus.Verified or ExpectedCareComplianceStatus.ExceptionApproved));
        if (hasUnresolvedMandatory)
        {
            return Result.Failure(CropSeasonErrors.UnresolvedMandatoryObligations);
        }

        var activeStage = _stages.FirstOrDefault(s => s.Status == CropSeasonStageStatus.Active);
        activeStage?.Close(endDate);

        Status = CropSeasonStatus.Closed;
        EndDate = endDate;
        return Result.Success();
    }

    public Result ReviewExceptionRequest(
        Guid adjustmentId,
        bool approve,
        Guid reviewerUserId,
        string reviewerCredentialRef,
        string reviewDecisionNote,
        DateOnly asOfDateVn,
        DateTimeOffset nowUtc,
        DateOnly? lastTaskVerifiedDate = null,
        VarietyLifecycle? baselineLifecycle = null,
        PhiScheduleBasis? phiBasis = null)
    {
        if (CarePlan is null)
        {
            return Result.Failure(CropSeasonErrors.NoCarePlan);
        }

        var adjustment = CarePlan.Adjustments.FirstOrDefault(a => a.Id == adjustmentId);
        if (adjustment is null)
        {
            return Result.Failure(VarietyLifecycleErrors.ExceptionAdjustmentNotFound(adjustmentId));
        }

        var stage = _stages.FirstOrDefault(s => s.Id == adjustment.TargetCropSeasonStageId);
        var expectedCare = stage?.ExpectedCares.FirstOrDefault(e => e.CareActionId == adjustment.CareActionId);

        if (!approve)
        {
            var rejectResult = adjustment.RejectException(reviewerUserId, reviewerCredentialRef, reviewDecisionNote, nowUtc);
            if (rejectResult.IsFailure)
            {
                return rejectResult;
            }

            expectedCare?.RevertToPlanned();
            return Result.Success();
        }

        if (stage is not null && expectedCare is not null)
        {
            var actionResult = ResolveAuthoritativeCareAction(stage, adjustment.CareActionId, baselineLifecycle);
            if (actionResult.IsFailure)
            {
                return Result.Failure(actionResult.Error);
            }

            var phiError = PhiScheduleRules.AssessChange(
                actionResult.Value, stage, expectedCare, adjustment.NewCycleIntervalDays, adjustment.NewOneTimeDate, lastTaskVerifiedDate, phiBasis);
            if (phiError != Error.None)
            {
                return Result.Failure(phiError);
            }
        }

        var approveResult = adjustment.ApproveException(reviewerUserId, reviewerCredentialRef, reviewDecisionNote, nowUtc);
        if (approveResult.IsFailure)
        {
            return approveResult;
        }

        if (Status == CropSeasonStatus.Active && adjustment.EffectiveDate <= asOfDateVn)
        {
            var applyResult = ApplyEffectiveAdjustment(
                adjustment.Id,
                asOfDateVn,
                nowUtc,
                lastTaskVerifiedDate,
                baselineLifecycle,
                phiBasis);
            if (applyResult.IsFailure)
            {
                return applyResult;
            }
        }
        else
        {
            expectedCare?.MarkExceptionApproved();
        }

        return Result.Success();
    }
}
