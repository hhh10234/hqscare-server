using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Services;

namespace HQSCare.Domain.Entities;

public sealed partial class CropSeason
{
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

            foreach (var action in nextSeasonalStage.CareActions)
            {
                var expected = action.Recurrence == CareActionRecurrence.OneTime ? nextStageOneTimeDates![action.Id] : reviewDate;
                if (!CarePlanDates.CanSetDueWindow(expected, action.AllowedToleranceDays))
                {
                    return Result.Failure<StageReview>(CropSeasonErrors.CarePlanDateOutOfRange);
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

            if (!PhiScheduleRules.HasRepresentableSchedule(actionResult.Value, stage, expectedCare,
                adjustment.NewCycleIntervalDays, adjustment.NewOneTimeDate, lastTaskVerifiedDate))
            {
                return Result.Failure(CropSeasonErrors.CarePlanOccurrenceDateOutOfRange);
            }

            var phiError = PhiScheduleRules.AssessChange(
                actionResult.Value, stage, expectedCare, adjustment.NewCycleIntervalDays, adjustment.NewOneTimeDate, lastTaskVerifiedDate, phiBasis);
            if (phiError != Error.None)
            {
                return Result.Failure(phiError);
            }
        }

        var approveResult = adjustment.ApproveException(reviewerUserId, reviewerCredentialRef, reviewDecisionNote, nowUtc, asOfDateVn);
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
