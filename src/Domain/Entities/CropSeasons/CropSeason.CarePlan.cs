using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Services;

namespace HQSCare.Domain.Entities;

public sealed partial class CropSeason
{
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

        var orderedSeasonalStages = currentLifecycleStage.SeasonalStages.OrderBy(stage => stage.StageOrder).ToList();
        var defaultReviewDate = EndDate;
        if (defaultReviewDate is null &&
            orderedSeasonalStages.Any(stage => expectedReviewDates?.ContainsKey(stage.Id) != true))
        {
            defaultReviewDate = CarePlanDates.AddDays(StartDate, 30);
            if (!defaultReviewDate.HasValue)
            {
                return Result.Failure<SeasonalCarePlan>(CropSeasonErrors.CarePlanDateOutOfRange);
            }
        }

        foreach (var action in initialSeasonalStage.CareActions)
        {
            var expected = action.Recurrence == CareActionRecurrence.OneTime ? oneTimeDates![action.Id] : StartDate;
            if (!CarePlanDates.CanSetDueWindow(expected, action.AllowedToleranceDays))
            {
                return Result.Failure<SeasonalCarePlan>(CropSeasonErrors.CarePlanDateOutOfRange);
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
        var orderedStageIds = Enumerable.Range(0, orderedSeasonalStages.Count)
            .Select(_ => Guid.NewGuid())
            .OrderBy(id => id)
            .ToList();

        for (var i = 0; i < orderedSeasonalStages.Count; i++)
        {
            var seasonalStage = orderedSeasonalStages[i];
            var revDate = expectedReviewDates != null && expectedReviewDates.TryGetValue(seasonalStage.Id, out var d)
                ? d
                : defaultReviewDate!.Value;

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
}
