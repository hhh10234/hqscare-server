using System.Text.Json;
using FluentValidation;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Messaging;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.CropSeasons;
using HQSCare.Application.Features.CropSeasons.DTOs;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.VarietyLifecycles.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Domain.Services;
using MediatR;

namespace HQSCare.Application.Features.VarietyLifecycles.Commands.ReviewProtocolException;

public sealed record ReviewProtocolExceptionCommand(
    Guid AdjustmentId,
    string? Decision,
    string? ReviewDecisionNote,
    string? ReviewerCredentialRef,
    string? RowVersion = null) : ICommand<Result<ProtocolExceptionReviewResponseDto>>, IPhiExceptionMutationCommand;

public sealed class ReviewProtocolExceptionCommandValidator : AbstractValidator<ReviewProtocolExceptionCommand>
{
    public ReviewProtocolExceptionCommandValidator()
    {
        RuleFor(x => x.AdjustmentId)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.IdRequired);

        RuleFor(x => x.Decision)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.ExceptionDecisionRequired)
            .Must(d => d is "Approve" or "Reject")
            .WithErrorCode(VarietyLifecycleValidationCodes.ExceptionDecisionInvalid);

        RuleFor(x => x.ReviewDecisionNote)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.ReviewDecisionNoteRequired)
            .Must(v => v!.Trim().Length <= CarePlanAdjustment.MaxReviewDecisionNoteLength)
            .WithErrorCode(VarietyLifecycleValidationCodes.ReviewDecisionNoteTooLong);

        RuleFor(x => x.ReviewerCredentialRef)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithErrorCode(VarietyLifecycleValidationCodes.ReviewerCredentialRefRequired)
            .Must(v => v!.Trim().Length <= CarePlanAdjustment.MaxReviewerCredentialRefLength)
            .WithErrorCode(VarietyLifecycleValidationCodes.ReviewerCredentialRefTooLong);
    }
}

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
    : IRequestHandler<ReviewProtocolExceptionCommand, Result<ProtocolExceptionReviewResponseDto>>
{
    public async Task<Result<ProtocolExceptionReviewResponseDto>> Handle(
        ReviewProtocolExceptionCommand request,
        CancellationToken cancellationToken)
    {
        var season = await cropSeasonRepository.GetWithPlanAndStagesByAdjustmentIdAsync(request.AdjustmentId, cancellationToken);
        if (season?.CarePlan is null)
        {
            return Result.Failure<ProtocolExceptionReviewResponseDto>(
                VarietyLifecycleErrors.ExceptionAdjustmentNotFound(request.AdjustmentId));
        }

        if (request.RowVersion is not null && (!RowVersionHelper.TryParse(request.RowVersion, out var rowVersion)
            || !season.RowVersion.AsSpan().SequenceEqual(rowVersion)))
        {
            return Result.Failure<ProtocolExceptionReviewResponseDto>(CommonErrors.ConcurrencyConflict);
        }

        var adjustment = season.CarePlan.Adjustments.FirstOrDefault(a => a.Id == request.AdjustmentId);
        if (adjustment is null || adjustment.DeviationClassification != CarePlanDeviationClassification.MajorExceptionRequired)
        {
            return Result.Failure<ProtocolExceptionReviewResponseDto>(
                VarietyLifecycleErrors.ExceptionAdjustmentNotFound(request.AdjustmentId));
        }

        if (adjustment.ApprovalStatus != CarePlanAdjustmentApprovalStatus.PendingExceptionReview)
        {
            return Result.Failure<ProtocolExceptionReviewResponseDto>(
                VarietyLifecycleErrors.ExceptionAlreadyReviewed);
        }

        var approve = string.Equals(request.Decision, "Approve", StringComparison.Ordinal);
        var nowUtc = timeProvider.GetUtcNow();
        var todayVn = timeProvider.GetVietnamToday();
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
            if (phiEvidence is not null && action is not null && PhiScheduleRules.RequiresReview(action))
            {
                var proposed = PhiScheduleRules.ProposedDate(stage, expectedCare, adjustment.NewCycleIntervalDays, adjustment.NewOneTimeDate, latestVerification);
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
            return Result.Failure<ProtocolExceptionReviewResponseDto>(reviewResult.Error);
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

        return Result.Success(new ProtocolExceptionReviewResponseDto(() => RowVersionHelper.ToBase64(season.RowVersion))
        {
            AdjustmentId = adjustment.Id,
            CropSeasonId = season.Id,
            ApprovalStatus = adjustment.ApprovalStatus,
            AdjustmentStatus = adjustment.Status,
            PhiDecision = PhiDecisionDto.From(Error.None, false),
            AppliedAt = adjustment.AppliedAt,
            AppliedExpectedDate = adjustment.AppliedExpectedDate,
            ReviewerCredentialRef = adjustment.ReviewerCredentialRef ?? string.Empty,
            ReviewDecisionNote = adjustment.ReviewDecisionNote ?? string.Empty,
            ReviewedAt = adjustment.ReviewedAt ?? nowUtc
        });
    }
}
