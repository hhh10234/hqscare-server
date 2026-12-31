using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons.Common;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.VarietyLifecycles.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Domain.Services;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.ReviewProtocolException;

internal sealed class ReviewProtocolExceptionCommandHandler(
    ICropSeasonRepository cropSeasonRepository,
    ICareTaskRepository? careTaskRepository,
    INotificationRepository notificationRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    PhiScheduleEvidence? phiEvidence = null,
    IPhiDecisionAudit? phiAudit = null)
    : IRequestHandler<ReviewProtocolExceptionCommand, Result<ProtocolExceptionReviewResponse>>
{
    public async Task<Result<ProtocolExceptionReviewResponse>> Handle(
        ReviewProtocolExceptionCommand request,
        CancellationToken cancellationToken)
    {
        if (!HQSCare.Application.Features.CropSeasons.SeasonAuthority.CanManage(currentUser))
        {
            return Result.Failure<ProtocolExceptionReviewResponse>(HQSCare.Application.Features.CropSeasons.SeasonAuthority.Forbidden);
        }

        var season = await cropSeasonRepository.GetWithPlanAndStagesByAdjustmentIdAsync(request.AdjustmentId, cancellationToken);
        if (season?.CarePlan is null)
        {
            return Result.Failure<ProtocolExceptionReviewResponse>(
                VarietyLifecycleErrors.ExceptionAdjustmentNotFound(request.AdjustmentId));
        }

        if (!RowVersionHelper.TryParse(request.RowVersion, out var rowVersion)
            || !season.RowVersion.AsSpan().SequenceEqual(rowVersion))
        {
            return Result.Failure<ProtocolExceptionReviewResponse>(CommonErrors.ConcurrencyConflict);
        }

        var adjustment = season.CarePlan.Adjustments.FirstOrDefault(a => a.Id == request.AdjustmentId);
        if (adjustment is null || adjustment.DeviationClassification != CarePlanDeviationClassification.MajorExceptionRequired)
        {
            return Result.Failure<ProtocolExceptionReviewResponse>(
                VarietyLifecycleErrors.ExceptionAdjustmentNotFound(request.AdjustmentId));
        }

        if (adjustment.ApprovalStatus != CarePlanAdjustmentApprovalStatus.PendingExceptionReview)
        {
            return Result.Failure<ProtocolExceptionReviewResponse>(
                VarietyLifecycleErrors.ExceptionAlreadyReviewed);
        }

        var approve = string.Equals(request.Decision, "Approve", StringComparison.Ordinal);
        var nowUtc = timeProvider.GetUtcNow();
        var todayVn = VietnamTime.ToVietnamDate(nowUtc);
        var stage = season.Stages.FirstOrDefault(s => s.Id == adjustment.TargetCropSeasonStageId);
        var expectedCare = stage?.ExpectedCares.FirstOrDefault(e => e.CareActionId == adjustment.CareActionId);
        DateOnly? latestVerification = null;
        PhiScheduleBasis? phiBasis = null;
        if (approve && stage is not null && expectedCare is not null)
        {
            var verifiedAt = careTaskRepository is null ? null
                : await careTaskRepository.GetLatestVerificationAsync(expectedCare.Id, cancellationToken);
            latestVerification = verifiedAt?.ToVietnamDate();
            var action = PhiScheduleEvidence.FindAction(season, adjustment.CareActionId);
            if (phiEvidence is not null && action is not null && PhiScheduleRules.RequiresReview(action)
                && PhiScheduleRules.ProposedDate(stage, expectedCare, adjustment.NewCycleIntervalDays, adjustment.NewOneTimeDate,
                    latestVerification) is { } proposed)
            {
                phiBasis = await phiEvidence.ReadAsync(season, action, [proposed], cancellationToken);
            }
        }

        var oldStatus = adjustment.ApprovalStatus.ToString();
        var reviewResult = season.ReviewExceptionRequest(
            request.AdjustmentId,
            approve,
            currentUser.Id,
            request.ReviewerCredentialRef!,
            request.ReviewDecisionNote!,
            todayVn,
            nowUtc,
            latestVerification,
            season.BaselineLifecycle,
            phiBasis);

        if (reviewResult.IsFailure)
        {
            if (phiAudit is not null && PhiScheduleRules.IsDenial(reviewResult.Error))
            {
                await phiAudit.RecordDenialAsync(ChangeHistory.Create(
                    entityType: nameof(CarePlanAdjustment), entityId: adjustment.Id, action: "Update", changedFields: "PhiDecision",
                    oldValues: null, newValues: JsonSerializer.Serialize(new { decision = request.Decision, errorCode = reviewResult.Error.Code }),
                    reason: reviewResult.Error.Code, changedBy: currentUser.Id, actorType: ActorType.User, changedAt: nowUtc,
                    clientIp: clientIpProvider.ClientIp), cancellationToken);
            }
            return Result.Failure<ProtocolExceptionReviewResponse>(reviewResult.Error);
        }

        cropSeasonRepository.MarkAdjustmentReviewed(season);

        if (!approve)
        {
            if (expectedCare is not null && careTaskRepository is not null)
            {
                var hasActiveTask = await careTaskRepository.HasOtherNonCancelledTasksForExpectedCareOccurrenceAsync(
                    expectedCare.Id,
                    expectedCare.OccurrenceNumber,
                    Guid.Empty,
                    cancellationToken);
                if (hasActiveTask)
                {
                    expectedCare.MarkTaskScheduled();
                }
            }
        }

        var ownerId = season.Zone?.MemberOrchard?.OwnerId;
        if (ownerId.HasValue && ownerId.Value != Guid.Empty)
        {
            var decisionVerb = approve ? "approved" : "rejected";
            var content = $"Your VietGAP protocol exception request for crop season '{season.SeasonName}' was {decisionVerb}. Decision note: {adjustment.ReviewDecisionNote}";
            var notification = Notification.Create(
                ownerId.Value,
                "ProtocolExceptionReviewed",
                content,
                nowUtc,
                referenceRecordType: RecordTypeWhitelist.CropSeason,
                referenceRecordId: season.Id,
                deduplicationKey: $"protocol-exception-reviewed:{adjustment.Id}");
            await notificationRepository.AddAsync(notification, cancellationToken);
        }

        var history = ChangeHistory.Create(
            entityType: nameof(CarePlanAdjustment),
            entityId: adjustment.Id,
            action: "Update",
            changedFields: "ApprovalStatus,Status,ReviewedByUserId,ReviewerCredentialRef,ReviewDecisionNote",
            oldValues: JsonSerializer.Serialize(new { ApprovalStatus = oldStatus }),
            newValues: JsonSerializer.Serialize(new
            {
                ApprovalStatus = adjustment.ApprovalStatus.ToString(),
                Status = adjustment.Status.ToString(),
                ReviewedByUserId = adjustment.ReviewedByUserId,
                ReviewerCredentialRef = adjustment.ReviewerCredentialRef,
                ReviewDecisionNote = adjustment.ReviewDecisionNote,
                AppliedExpectedDate = adjustment.AppliedExpectedDate
            }),
            reason: adjustment.ReviewDecisionNote,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: nowUtc,
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success(new ProtocolExceptionReviewResponse(() => RowVersionHelper.ToBase64(season.RowVersion))
        {
            AdjustmentId = adjustment.Id,
            CropSeasonId = season.Id,
            ApprovalStatus = adjustment.ApprovalStatus,
            AdjustmentStatus = adjustment.Status,
            PhiDecision = PhiDecisionResponse.From(Error.None, false),
            AppliedAt = adjustment.AppliedAt,
            AppliedExpectedDate = adjustment.AppliedExpectedDate,
            ReviewerCredentialRef = adjustment.ReviewerCredentialRef ?? string.Empty,
            ReviewDecisionNote = adjustment.ReviewDecisionNote ?? string.Empty,
            ReviewedAt = adjustment.ReviewedAt ?? nowUtc
        });
    }
}
