using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;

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

        if (zone.MemberOrchardId != baselineLifecycle.MemberOrchardId)
        {
            return Result.Failure<CropSeason>(CropSeasonErrors.CrossOrchardExpense);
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
        IReadOnlyDictionary<Guid, DateOnly>? expectedReviewDates = null)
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

        var plan = SeasonalCarePlan.Create(Id, baselineLifecycle.Version, createdDate);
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
                        stage.AddExpectedCare(action.Id, StartDate);
                    }
                    else if (action.Recurrence == CareActionRecurrence.OneTime)
                    {
                        var otd = oneTimeDates![action.Id];
                        stage.AddExpectedCare(action.Id, otd);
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

        if (effectiveDate < StartDate || (EndDate.HasValue && effectiveDate > EndDate.Value))
        {
            return Result.Failure<CarePlanAdjustment>(CropSeasonErrors.InvalidDates);
        }

        var activeStage = _stages.FirstOrDefault(s => s.Status == CropSeasonStageStatus.Active);
        var expectedCare = activeStage?.ExpectedCares.FirstOrDefault(e => e.CareActionId == careActionId);
        if (expectedCare == null)
        {
            return Result.Failure<CarePlanAdjustment>(CropSeasonErrors.CareActionNotFound);
        }

        var adjustment = CarePlan.AddAdjustment(
            careActionId,
            originalRule,
            adjustedRule,
            reason,
            effectiveDate,
            newCycleIntervalDays,
            lastTaskVerifiedDate);

        if (asOfDate.HasValue && asOfDate.Value >= effectiveDate)
        {
            ApplyAdjustmentToActiveStage(activeStage!, adjustment, lastTaskVerifiedDate);
        }

        return Result.Success(adjustment);
    }

    public Result ApplyEffectiveAdjustment(
        Guid adjustmentId,
        DateOnly asOfDate,
        DateOnly? lastTaskVerifiedDate = null)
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

        if (asOfDate < adjustment.EffectiveDate)
        {
            return Result.Success();
        }

        var activeStage = _stages.FirstOrDefault(s => s.Status == CropSeasonStageStatus.Active);
        if (activeStage == null)
        {
            return Result.Failure(CropSeasonErrors.StageNotFound);
        }

        var expectedCare = activeStage.ExpectedCares.FirstOrDefault(e => e.CareActionId == adjustment.CareActionId);
        if (expectedCare == null)
        {
            return Result.Failure(CropSeasonErrors.CareActionNotFound);
        }

        ApplyAdjustmentToActiveStage(activeStage, adjustment, lastTaskVerifiedDate);
        return Result.Success();
    }

    public Result ApplyEffectiveAdjustments(
        DateOnly asOfDate,
        DateOnly? lastTaskVerifiedDate = null,
        Guid? careActionId = null)
    {
        if (Status != CropSeasonStatus.Active)
        {
            return Result.Failure(CropSeasonErrors.SeasonNotActive);
        }

        if (CarePlan == null)
        {
            return Result.Failure(Error.Validation("CropSeason.NoCarePlan", "Care plan has not been applied to this crop season."));
        }

        var activeStage = _stages.FirstOrDefault(s => s.Status == CropSeasonStageStatus.Active);
        if (activeStage == null)
        {
            return Result.Failure(CropSeasonErrors.StageNotFound);
        }

        var activeActionIds = activeStage.ExpectedCares.Select(e => e.CareActionId).ToHashSet();

        var effectiveAdjustments = CarePlan.Adjustments
            .Where(a => activeActionIds.Contains(a.CareActionId)
                     && (!careActionId.HasValue || a.CareActionId == careActionId.Value)
                     && a.EffectiveDate <= asOfDate)
            .OrderBy(a => a.EffectiveDate);

        foreach (var adjustment in effectiveAdjustments)
        {
            ApplyAdjustmentToActiveStage(activeStage, adjustment, lastTaskVerifiedDate);
        }

        return Result.Success();
    }

    private static void ApplyAdjustmentToActiveStage(
        CropSeasonStage activeStage,
        CarePlanAdjustment adjustment,
        DateOnly? lastTaskVerifiedDateOverride = null)
    {
        var expectedCare = activeStage.ExpectedCares.FirstOrDefault(e => e.CareActionId == adjustment.CareActionId);
        if (expectedCare == null)
        {
            return;
        }

        if (!adjustment.NewCycleIntervalDays.HasValue || adjustment.NewCycleIntervalDays.Value <= 0)
        {
            return;
        }

        var verifiedDate = lastTaskVerifiedDateOverride ?? adjustment.LastTaskVerifiedDate;
        if (verifiedDate.HasValue)
        {
            var recalculatedDate = verifiedDate.Value.AddDays(adjustment.NewCycleIntervalDays.Value);
            activeStage.UpdateExpectedCareDate(adjustment.CareActionId, recalculatedDate);
        }
        else
        {
            activeStage.UpdateExpectedCareDate(adjustment.CareActionId, activeStage.StartDate!.Value);
        }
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
                return Result.Failure<StageReview>(Error.Validation("CropSeason.BaselineLifecycleRequired", "Baseline lifecycle is required for stage transition."));
            }

            if (lifecycle.Id != BaselineLifecycleId)
            {
                return Result.Failure<StageReview>(Error.Validation("CropSeason.BaselineLifecycleMismatch", "Baseline lifecycle identifier does not match."));
            }

            var currentLifecycleStage = lifecycle.Stages.FirstOrDefault(s => s.Id == CurrentLifecycleStageId);
            if (currentLifecycleStage == null)
            {
                return Result.Failure<StageReview>(Error.Validation("CropSeason.LifecycleStageNotFound", "Current lifecycle stage does not belong to the baseline lifecycle."));
            }

            var nextSeasonalStage = currentLifecycleStage.SeasonalStages.FirstOrDefault(s => s.Id == nextStage.SeasonalStageId);
            if (nextSeasonalStage == null)
            {
                return Result.Failure<StageReview>(Error.Validation("CropSeason.SeasonalStageNotFound", "Next seasonal stage does not belong to the baseline lifecycle."));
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

            foreach (var action in nextSeasonalStage.CareActions)
            {
                if (action.Recurrence == CareActionRecurrence.Recurring)
                {
                    nextStage.AddExpectedCare(action.Id, reviewDate);
                }
                else if (action.Recurrence == CareActionRecurrence.OneTime)
                {
                    var otd = nextStageOneTimeDates![action.Id];
                    nextStage.AddExpectedCare(action.Id, otd);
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

        var activeStage = _stages.FirstOrDefault(s => s.Status == CropSeasonStageStatus.Active);
        activeStage?.Close(endDate);

        Status = CropSeasonStatus.Closed;
        EndDate = endDate;
        return Result.Success();
    }
}
