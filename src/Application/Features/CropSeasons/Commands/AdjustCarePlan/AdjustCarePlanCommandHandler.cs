using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Domain.Services;
using MediatR;

namespace HQSCare.Application.Features.CropSeasons.Commands.AdjustCarePlan;

internal sealed class AdjustCarePlanCommandHandler(
    IAdjustCarePlanContextLoader contextLoader,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    IUserRepository? userRepository = null,
    INotificationRepository? notificationRepository = null,
    PhiScheduleEvidence? phiEvidence = null,
    IPhiDecisionAudit? phiAudit = null)
    : IRequestHandler<AdjustCarePlanCommand, Result<AdjustCarePlanResponseDto>>
{
    private static readonly TimeZoneInfo _vietnamTimeZone = TimeZoneInfo.FindSystemTimeZoneById(VietnamTime.TimeZoneId);

    public async Task<Result<AdjustCarePlanResponseDto>> Handle(
        AdjustCarePlanCommand request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!RowVersionHelper.TryParse(request.RowVersion, out var originalRowVersion))
        {
            return Result.Failure<AdjustCarePlanResponseDto>(CommonErrors.ConcurrencyConflict);
        }

        if (!request.EffectiveDate.HasValue || request.EffectiveDate.Value == default)
        {
            return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.InvalidDates);
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.AdjustmentReasonRequired);
        }

        if (string.IsNullOrWhiteSpace(request.AdjustedRule))
        {
            return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.InvalidAdjustmentPayload);
        }

        var effectiveDate = request.EffectiveDate.Value;
        var loadResult = await contextLoader.LoadForAdjustmentAsync(
            request.CropSeasonId,
            currentUser.Id,
            request.CareActionId,
            effectiveDate,
            originalRowVersion,
            IAdjustCarePlanContextLoader.BoundedPendingTakeLimit,
            cancellationToken);

        if (loadResult.IsFailure)
        {
            return Result.Failure<AdjustCarePlanResponseDto>(loadResult.Error);
        }

        var context = loadResult.Value;
        var season = context.Season;

        if (context.OwnerId != currentUser.Id ||
            season.Zone?.MemberOrchard is null ||
            season.Zone.MemberOrchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        if (context.PendingLoadLimit < IAdjustCarePlanContextLoader.BoundedPendingTakeLimit ||
            context.CareActionId != request.CareActionId ||
            context.EffectiveDate != effectiveDate)
        {
            return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.InvalidAdjustmentPayload);
        }

        if (!season.RowVersion.AsSpan().SequenceEqual(originalRowVersion))
        {
            return Result.Failure<AdjustCarePlanResponseDto>(CommonErrors.ConcurrencyConflict);
        }

        if (season.CarePlan is null)
        {
            return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.NoCarePlan);
        }

        if (season.Status != CropSeasonStatus.Active)
        {
            return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.SeasonNotActive);
        }

        var activeStage = season.Stages.FirstOrDefault(s => s.Status == CropSeasonStageStatus.Active);
        if (activeStage is null)
        {
            return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.StageNotFound);
        }

        if (context.ActiveStageId != Guid.Empty && context.ActiveStageId != activeStage.Id)
        {
            return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.TargetStageMismatch);
        }

        var expectedCare = activeStage.ExpectedCares.FirstOrDefault(e => e.CareActionId == request.CareActionId);
        if (expectedCare is null)
        {
            return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.CareActionNotFound);
        }

        var careActionResult = ResolveAuthoritativeCareAction(season, activeStage, request.CareActionId);
        if (careActionResult.IsFailure)
        {
            return Result.Failure<AdjustCarePlanResponseDto>(careActionResult.Error);
        }

        var careAction = careActionResult.Value;

        if (effectiveDate < season.StartDate || (season.EndDate.HasValue && effectiveDate > season.EndDate.Value))
        {
            return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.InvalidDates);
        }

        if (request.NewCycleIntervalDays.HasValue && request.NewOneTimeDate.HasValue)
        {
            return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.InvalidAdjustmentPayload);
        }

        if (careAction.Recurrence == CareActionRecurrence.Recurring)
        {
            if (request.NewOneTimeDate.HasValue)
            {
                return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.OneTimeDateNotAllowedForRecurring);
            }

            if (request.NewCycleIntervalDays.HasValue && request.NewCycleIntervalDays.Value <= 0)
            {
                return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.InvalidCycleIntervalDays);
            }
        }
        else if (careAction.Recurrence == CareActionRecurrence.OneTime)
        {
            if (request.NewCycleIntervalDays.HasValue)
            {
                return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.CycleIntervalNotAllowedForOneTime);
            }

            if (request.NewOneTimeDate.HasValue)
            {
                if ((activeStage.StartDate.HasValue && request.NewOneTimeDate.Value < activeStage.StartDate.Value) ||
                    (season.EndDate.HasValue && request.NewOneTimeDate.Value > season.EndDate.Value))
                {
                    return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.InvalidDates);
                }
            }
        }

        if (context.HasPendingExceptionReview ||
            season.CarePlan.Adjustments.Any(a =>
                a.CareActionId == request.CareActionId &&
                a.TargetCropSeasonStageId == activeStage.Id &&
                a.ApprovalStatus == CarePlanAdjustmentApprovalStatus.PendingExceptionReview))
        {
            return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.PendingExceptionAlreadyExists);
        }

        if (context.HasDuplicateForEffectiveDate ||
            season.CarePlan.Adjustments.Any(a =>
                a.CareActionId == request.CareActionId &&
                a.TargetCropSeasonStageId == activeStage.Id &&
                a.ApprovalStatus != CarePlanAdjustmentApprovalStatus.Rejected &&
                a.EffectiveDate == effectiveDate))
        {
            return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.AdjustmentAlreadyExistsForDate);
        }

        if (context.HasAppliedAtOrAfterEffectiveDate ||
            season.CarePlan.Adjustments.Any(a =>
                a.CareActionId == request.CareActionId &&
                a.TargetCropSeasonStageId == activeStage.Id &&
                a.ApprovalStatus != CarePlanAdjustmentApprovalStatus.Rejected &&
                a.Status == CarePlanAdjustmentStatus.Applied &&
                a.EffectiveDate >= effectiveDate))
        {
            return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.BackdatedAdjustmentConflict);
        }

        if (context.HasBlockingFailedPredecessor ||
            season.CarePlan.Adjustments.Any(a =>
                a.CareActionId == request.CareActionId &&
                a.TargetCropSeasonStageId == activeStage.Id &&
                a.ApprovalStatus != CarePlanAdjustmentApprovalStatus.Rejected &&
                a.Status == CarePlanAdjustmentStatus.Failed &&
                a.EffectiveDate <= effectiveDate))
        {
            return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.AdjustmentChainBlocked);
        }

        var nowUtc = timeProvider.GetUtcNow();
        var todayVn = ToVietnamDate(nowUtc);

        if (effectiveDate <= todayVn && context.OlderPendingCount > 50)
        {
            return Result.Failure<AdjustCarePlanResponseDto>(CropSeasonErrors.AdjustmentBacklogPending);
        }

        DateOnly? latestVerifiedDateVn = context.LatestVerifiedAtUtc.HasValue
            ? ToVietnamDate(context.LatestVerifiedAtUtc.Value)
            : null;

        var originalRule = DeriveOriginalRule(context, season.CarePlan, activeStage.Id, careAction, effectiveDate);
        var previousExpectedDate = expectedCare.ExpectedDate;
        var pendingIdsBefore = season.CarePlan.Adjustments
            .Where(a => a.CareActionId == request.CareActionId
                     && a.TargetCropSeasonStageId == activeStage.Id
                     && a.Status == CarePlanAdjustmentStatus.Pending
                     && a.EffectiveDate < effectiveDate)
            .Select(a => a.Id)
            .ToHashSet();

        PhiScheduleBasis? phiBasis = null;
        if (phiEvidence is not null && PhiScheduleRules.RequiresReview(careAction))
        {
            var proposedDates = season.CarePlan.Adjustments
                .Where(a => effectiveDate <= todayVn && pendingIdsBefore.Contains(a.Id))
                .Select(a => PhiScheduleRules.ProposedDate(activeStage, expectedCare, a.NewCycleIntervalDays, a.NewOneTimeDate, latestVerifiedDateVn))
                .Append(PhiScheduleRules.ProposedDate(activeStage, expectedCare, request.NewCycleIntervalDays, request.NewOneTimeDate, latestVerifiedDateVn));
            phiBasis = await phiEvidence.ReadAsync(season, careAction, proposedDates, cancellationToken);
        }

        var adjustResult = season.AdjustCarePlan(
            request.CareActionId,
            originalRule,
            request.AdjustedRule!,
            request.Reason!,
            effectiveDate,
            todayVn,
            nowUtc,
            request.NewCycleIntervalDays,
            request.NewOneTimeDate,
            latestVerifiedDateVn,
            activeStage.Id,
            season.BaselineLifecycle,
            phiBasis);

        if (adjustResult.IsFailure)
        {
            if (phiAudit is not null && PhiScheduleRules.IsDenial(adjustResult.Error))
            {
                await phiAudit.RecordDenialAsync(ChangeHistory.Create(
                    entityType: nameof(CropSeason), entityId: season.Id, action: "Update", changedFields: "PhiDecision",
                    oldValues: null,
                    newValues: JsonSerializer.Serialize(new { request.CareActionId, effectiveDate, request.NewCycleIntervalDays, request.NewOneTimeDate, errorCode = adjustResult.Error.Code }),
                    reason: adjustResult.Error.Code, changedBy: currentUser.Id, actorType: ActorType.User, changedAt: nowUtc,
                    clientIp: clientIpProvider.ClientIp), cancellationToken);
            }
            return Result.Failure<AdjustCarePlanResponseDto>(adjustResult.Error);
        }

        var adjustment = adjustResult.Value;
        var drainedIds = season.CarePlan.Adjustments
            .Where(a => pendingIdsBefore.Contains(a.Id) && a.Status == CarePlanAdjustmentStatus.Applied)
            .OrderBy(a => a.EffectiveDate)
            .ThenBy(a => a.Id)
            .Select(a => a.Id)
            .ToList();

        contextLoader.MarkParentModified(season);

        var oldValues = JsonSerializer.Serialize(new
        {
            expectedDate = previousExpectedDate,
            originalRule
        });

        var newValues = JsonSerializer.Serialize(new
        {
            adjustmentId = adjustment.Id,
            careActionId = adjustment.CareActionId,
            targetStageId = adjustment.TargetCropSeasonStageId,
            adjustedRule = adjustment.AdjustedRule,
            effectiveDate = adjustment.EffectiveDate,
            newCycleIntervalDays = adjustment.NewCycleIntervalDays,
            newOneTimeDate = adjustment.NewOneTimeDate,
            status = adjustment.Status.ToString(),
            appliedExpectedDate = adjustment.AppliedExpectedDate,
            anchorVerifiedDate = adjustment.AnchorVerifiedDate,
            drainedAdjustmentIds = drainedIds
        });

        var changedFields = adjustment.Status == CarePlanAdjustmentStatus.Applied
            ? "CarePlanAdjustments,ExpectedCares"
            : "CarePlanAdjustments";

        var history = ChangeHistory.Create(
            entityType: "CropSeason",
            entityId: season.Id,
            action: "Update",
            changedFields: changedFields,
            oldValues: oldValues,
            newValues: newValues,
            reason: adjustment.Reason,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: nowUtc,
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        if (adjustment.ApprovalStatus == CarePlanAdjustmentApprovalStatus.PendingExceptionReview
            && userRepository is not null
            && notificationRepository is not null)
        {
            var repUserIds = await userRepository.GetActiveCooperativeRepresentativeIdsAsync(cancellationToken);
            if (repUserIds.Count > 0)
            {
                var content = $"Orchard '{season.Zone.MemberOrchard.OrchardName}' requested a VietGAP protocol exception for mandatory care '{careAction.CareType}' in season '{season.SeasonName}'.";
                var notifications = repUserIds
                    .Distinct()
                    .Select(repId => Notification.Create(
                        repId,
                        "ProtocolExceptionRequested",
                        content,
                        nowUtc,
                        referenceRecordType: RecordTypeWhitelist.CropSeason,
                        referenceRecordId: season.Id,
                        deduplicationKey: $"protocol-exception-req:{adjustment.Id}:{repId}"))
                    .ToList();

                await notificationRepository.AddRangeAsync(notifications, cancellationToken);
            }
        }

        return Result.Success(new AdjustCarePlanResponseDto(() => RowVersionHelper.ToBase64(season.RowVersion))
        {
            AdjustmentId = adjustment.Id,
            CropSeasonId = season.Id,
            CareActionId = adjustment.CareActionId,
            TargetStageId = adjustment.TargetCropSeasonStageId,
            BaselineRuleSnapshot = adjustment.BaselineRuleSnapshot,
            OriginalRule = adjustment.OriginalRule,
            AdjustedRule = adjustment.AdjustedRule,
            Reason = adjustment.Reason,
            EffectiveDate = adjustment.EffectiveDate,
            NewCycleIntervalDays = adjustment.NewCycleIntervalDays,
            NewOneTimeDate = adjustment.NewOneTimeDate,
            Status = adjustment.Status.ToString(),
            DeviationClassification = adjustment.DeviationClassification,
            ApprovalStatus = adjustment.ApprovalStatus,
            PhiDecision = PhiDecisionDto.From(Error.None, adjustment.ApprovalStatus == CarePlanAdjustmentApprovalStatus.PendingExceptionReview),
            AppliedAt = adjustment.AppliedAt,
            AppliedExpectedDate = adjustment.AppliedExpectedDate,
            AnchorVerifiedDate = adjustment.AnchorVerifiedDate
        });
    }

    private static DateOnly ToVietnamDate(DateTimeOffset utcTimestamp)
    {
        var local = TimeZoneInfo.ConvertTime(utcTimestamp, _vietnamTimeZone);
        return DateOnly.FromDateTime(local.DateTime);
    }

    private static Result<CareAction> ResolveAuthoritativeCareAction(
        CropSeason season,
        CropSeasonStage activeStage,
        Guid careActionId)
    {
        var lifecycle = season.BaselineLifecycle;
        if (lifecycle is null)
        {
            return Result.Failure<CareAction>(VarietyLifecycleErrors.NotFound(season.BaselineLifecycleId));
        }

        if (lifecycle.Id != season.BaselineLifecycleId)
        {
            return Result.Failure<CareAction>(CropSeasonErrors.LifecycleStageNotFound);
        }

        var currentLifecycleStage = lifecycle.Stages.FirstOrDefault(s => s.Id == season.CurrentLifecycleStageId);
        if (currentLifecycleStage is null)
        {
            return Result.Failure<CareAction>(CropSeasonErrors.LifecycleStageNotFound);
        }

        var seasonalStage = currentLifecycleStage.SeasonalStages.FirstOrDefault(s => s.Id == activeStage.SeasonalStageId);
        if (seasonalStage is null)
        {
            return Result.Failure<CareAction>(CropSeasonErrors.StageNotFound);
        }

        var careAction = seasonalStage.CareActions.FirstOrDefault(a => a.Id == careActionId);
        if (careAction is null)
        {
            return Result.Failure<CareAction>(CropSeasonErrors.CareActionNotFound);
        }

        return Result.Success(careAction);
    }

    private static string DeriveOriginalRule(
        AdjustCarePlanContext context,
        SeasonalCarePlan carePlan,
        Guid activeStageId,
        CareAction careAction,
        DateOnly effectiveDate)
    {
        if (!string.IsNullOrWhiteSpace(context.ObservedOriginalRule))
        {
            return context.ObservedOriginalRule.Trim();
        }

        var predecessor = carePlan.Adjustments
            .Where(a => a.CareActionId == careAction.Id
                     && a.TargetCropSeasonStageId == activeStageId
                     && a.EffectiveDate < effectiveDate
                     && a.Status != CarePlanAdjustmentStatus.Superseded)
            .OrderByDescending(a => a.EffectiveDate)
            .ThenByDescending(a => a.Id)
            .FirstOrDefault();

        if (predecessor is not null)
        {
            return predecessor.AdjustedRule;
        }

        if (careAction.Recurrence == CareActionRecurrence.Recurring)
        {
            var baseRule = $"{careAction.CareType}: every {careAction.CycleIntervalDays} day(s)";
            return string.IsNullOrWhiteSpace(careAction.Instructions)
                ? baseRule
                : $"{baseRule} ({careAction.Instructions})";
        }

        var oneTimeRule = $"{careAction.CareType}: one-time ({careAction.Milestone})";
        return string.IsNullOrWhiteSpace(careAction.Instructions)
            ? oneTimeRule
            : $"{oneTimeRule} - {careAction.Instructions}";
    }
}
