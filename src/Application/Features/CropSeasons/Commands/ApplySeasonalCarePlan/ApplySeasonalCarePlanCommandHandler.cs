using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using HQSCare.Application.Features.CareTasks.Common;

namespace HQSCare.Application.Features.CropSeasons.Commands.ApplySeasonalCarePlan;

internal sealed class ApplySeasonalCarePlanCommandHandler(
    ICropSeasonRepository cropSeasonRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    IProtocolAdoptionRepository protocolAdoptionRepository,
    IVarietyLifecycleRepository varietyLifecycleRepository,
    ICropSeasonQueries cropSeasonQueries,
    PendingCareTaskMaterializer? pendingCareTaskMaterializer = null,
    IUserRepository? users = null,
    INotificationRepository? notifications = null)
    : IRequestHandler<ApplySeasonalCarePlanCommand, Result<ApplySeasonalCarePlanResponse>>
{
    public async Task<Result<ApplySeasonalCarePlanResponse>> Handle(
        ApplySeasonalCarePlanCommand request,
        CancellationToken cancellationToken)
    {
        if (!SeasonAuthority.CanManage(currentUser))
        {
            return Result.Failure<ApplySeasonalCarePlanResponse>(SeasonAuthority.Forbidden);
        }

        if (!RowVersionHelper.TryParse(request.RowVersion, out var originalRowVersion))
        {
            return Result.Failure<ApplySeasonalCarePlanResponse>(CommonErrors.ConcurrencyConflict);
        }

        var season = await cropSeasonRepository.GetForCarePlanApplicationAsync(
            request.CropSeasonId,
            originalRowVersion,
            cancellationToken);

        if (season is null || season.Zone?.MemberOrchard is null || season.Zone.MemberOrchard.OwnerId is null)
        {
            return Result.Failure<ApplySeasonalCarePlanResponse>(CropSeasonErrors.NotFound(request.CropSeasonId));
        }

        if (!season.RowVersion.SequenceEqual(originalRowVersion))
        {
            return Result.Failure<ApplySeasonalCarePlanResponse>(CommonErrors.ConcurrencyConflict);
        }

        if (season.CarePlan is not null)
        {
            return Result.Failure<ApplySeasonalCarePlanResponse>(CropSeasonErrors.CarePlanAlreadyApplied);
        }

        if (season.Status != CropSeasonStatus.Active)
        {
            return Result.Failure<ApplySeasonalCarePlanResponse>(CropSeasonErrors.SeasonNotActive);
        }

        if (season.BaselineLifecycle is null)
        {
            return Result.Failure<ApplySeasonalCarePlanResponse>(
                VarietyLifecycleErrors.NotFound(season.BaselineLifecycleId));
        }

        var nowUtc = timeProvider.GetUtcNow();
        var createdDate = nowUtc.ToVietnamDate();
        var eligibility = ProtocolEligibility.CheckEffectiveDate(season.BaselineLifecycle, createdDate);
        if (eligibility.IsFailure)
        {
            return Result.Failure<ApplySeasonalCarePlanResponse>(eligibility.Error);
        }

        var currentLifecycleStage = season.BaselineLifecycle.Stages.FirstOrDefault(s => s.Id == season.CurrentLifecycleStageId);
        if (currentLifecycleStage is null)
        {
            return Result.Failure<ApplySeasonalCarePlanResponse>(CropSeasonErrors.LifecycleStageNotFound);
        }

        if (currentLifecycleStage.SeasonalStages.Count == 0)
        {
            return Result.Failure<ApplySeasonalCarePlanResponse>(VarietyLifecycleErrors.SeasonalStagesRequired);
        }

        var initialSeasonalStage = currentLifecycleStage.SeasonalStages.FirstOrDefault(s => s.Id == season.InitialSeasonalStageId);
        if (initialSeasonalStage is null)
        {
            return Result.Failure<ApplySeasonalCarePlanResponse>(CropSeasonErrors.InitialSeasonalStageMismatch);
        }

        var oneTimeDates = request.OneTimeDates ?? new Dictionary<Guid, DateOnly>();

        foreach (var actionId in oneTimeDates.Keys)
        {
            var action = initialSeasonalStage.CareActions.FirstOrDefault(a => a.Id == actionId);
            if (action is null || action.Recurrence != CareActionRecurrence.OneTime)
            {
                return Result.Failure<ApplySeasonalCarePlanResponse>(CropSeasonErrors.InvalidCareActionInOneTimeDates);
            }
        }

        var oneTimeActions = initialSeasonalStage.CareActions.Where(a => a.Recurrence == CareActionRecurrence.OneTime).ToList();
        if (oneTimeActions.Any(action => !oneTimeDates.ContainsKey(action.Id)))
        {
            return Result.Failure<ApplySeasonalCarePlanResponse>(CropSeasonErrors.OneTimeExpectedDateRequired);
        }

        foreach (var kvp in oneTimeDates)
        {
            if (kvp.Value < season.StartDate || (season.EndDate.HasValue && kvp.Value > season.EndDate.Value))
            {
                return Result.Failure<ApplySeasonalCarePlanResponse>(CropSeasonErrors.InvalidDates);
            }
        }

        if (request.ExpectedReviewDates is not null && request.ExpectedReviewDates.Count > 0)
        {
            var validStageIds = currentLifecycleStage.SeasonalStages.Select(s => s.Id).ToHashSet();
            foreach (var kvp in request.ExpectedReviewDates)
            {
                if (!validStageIds.Contains(kvp.Key))
                {
                    return Result.Failure<ApplySeasonalCarePlanResponse>(CropSeasonErrors.InvalidSeasonalStageInExpectedReviewDates);
                }

                if (kvp.Value < season.StartDate || (season.EndDate.HasValue && kvp.Value > season.EndDate.Value))
                {
                    return Result.Failure<ApplySeasonalCarePlanResponse>(CropSeasonErrors.InvalidDates);
                }
            }
        }

        var adoption = await protocolAdoptionRepository.GetByLifecycleAndOrchardAsync(
            season.BaselineLifecycleId, season.Zone.MemberOrchardId, cancellationToken);
        if (season.Zone.MemberOrchard.Status != OrchardStatus.Active || !ProtocolEligibility.HasAssignment(season.BaselineLifecycle, adoption, season.Zone.MemberOrchardId))
        {
            return Result.Failure<ApplySeasonalCarePlanResponse>(CropSeasonErrors.ProtocolScopeExcluded);
        }

        var current = await varietyLifecycleRepository.CheckCurrentForOrchardAsync(
            season.BaselineLifecycle, season.Zone.MemberOrchardId, createdDate, cancellationToken);
        if (current.IsFailure)
        {
            return Result.Failure<ApplySeasonalCarePlanResponse>(current.Error);
        }

        if (!await cropSeasonQueries.HasActivePlantsInZoneAsync(season.ZoneId, season.VarietyId, cancellationToken))
        {
            return Result.Failure<ApplySeasonalCarePlanResponse>(CropSeasonErrors.NoActivePlantsInZone);
        }

        if (users is not null && await users.GetByIdAsync(season.Zone.MemberOrchard.OwnerId.Value, cancellationToken)
            is not { IsActive: true, IsDeleted: false, Role: HQSCare.Domain.Constants.Roles.OrchardOwner })
        {
            return Result.Failure<ApplySeasonalCarePlanResponse>(CropSeasonErrors.ProtocolScopeExcluded);
        }

        var existingStageIds = season.Stages.Select(s => s.Id).ToHashSet();
        var applyResult = season.ApplyCarePlan(
            season.BaselineLifecycle,
            createdDate,
            oneTimeDates,
            request.ExpectedReviewDates,
            adoption!.Id,
            season.Zone.MemberOrchard.OwnerId.Value);

        if (applyResult.IsFailure)
        {
            return Result.Failure<ApplySeasonalCarePlanResponse>(applyResult.Error);
        }

        var plan = applyResult.Value;
        adoption.MarkSeasonApplied(season.Id);
        var newStages = season.Stages.Where(s => !existingStageIds.Contains(s.Id)).ToList();
        cropSeasonRepository.TrackNewCarePlan(season, plan, newStages);

        var activeStageEntity = season.Stages.First(s => s.Status == CropSeasonStageStatus.Active);

        IReadOnlyDictionary<Guid, Guid> pendingTaskIds = new Dictionary<Guid, Guid>();
        if (pendingCareTaskMaterializer is not null)
        {
            var pending = await pendingCareTaskMaterializer.MaterializeAsync(season.Zone.MemberOrchardId, season.Id,
                activeStageEntity, activeStageEntity.ExpectedCares, nowUtc, cancellationToken);
            if (pending.IsFailure)
            {
                return Result.Failure<ApplySeasonalCarePlanResponse>(pending.Error);
            }

            pendingTaskIds = pending.Value;
        }

        if (notifications is not null)
        {
            await notifications.AddAsync(Notification.Create(season.Zone.MemberOrchard.OwnerId.Value, "SeasonPlanAssigned",
                $"Care plan assigned for {season.SeasonName}.", nowUtc,
                referenceRecordType: HQSCare.Application.Features.Dashboards.Common.RecordTypeWhitelist.CropSeason,
                referenceRecordId: season.Id, deduplicationKey: $"season-plan:{season.Id}"), cancellationToken);
        }

        var activeStageDto = new CropSeasonStageResponse
        {
            StageId = activeStageEntity.Id,
            StageName = activeStageEntity.StageName,
            StageOrder = activeStageEntity.StageOrder,
            Status = activeStageEntity.Status.ToString(),
            StartDate = activeStageEntity.StartDate,
            ExpectedReviewDate = activeStageEntity.ExpectedReviewDate,
            ExpectedCares = activeStageEntity.ExpectedCares.Select(ec =>
            {
                var action = initialSeasonalStage.CareActions.First(ca => ca.Id == ec.CareActionId);
                return new ExpectedCareResponse
                {
                    ExpectedCareId = ec.Id,
                    PendingCareTaskId = pendingTaskIds.TryGetValue(ec.Id, out var taskId) ? taskId : null,
                    CareActionId = ec.CareActionId,
                    CareType = action.CareType,
                    Recurrence = action.Recurrence.ToString(),
                    ExpectedDate = ec.ExpectedDate,
                    EnforcementLevel = ec.EnforcementLevel,
                    AssignedOwnerUserId = ec.AssignedOwnerUserId,
                    DueWindowStart = ec.DueWindowStart,
                    DueWindowEnd = ec.DueWindowEnd,
                    ComplianceStatus = ec.ComplianceStatus
                };
            }).ToList()
        };

        var warnings = initialSeasonalStage.CareActions.Count == 0
            ? ["Initial seasonal stage contains no care actions."]
            : Array.Empty<string>();

        var oldValues = JsonSerializer.Serialize(new
        {
            carePlanId = (Guid?)null,
            activeCropSeasonStageId = (Guid?)null,
            expectedCaresCount = 0
        });

        var newValues = JsonSerializer.Serialize(new
        {
            carePlanId = plan.Id,
            activeCropSeasonStageId = activeStageEntity.Id,
            expectedCaresCount = season.Stages.Sum(s => s.ExpectedCares.Count)
        });

        var history = ChangeHistory.Create(
            entityType: "CropSeason",
            entityId: season.Id,
            action: "Update",
            changedFields: "CarePlanId,ActiveCropSeasonStageId,ExpectedCaresCount",
            oldValues: oldValues,
            newValues: newValues,
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow(),
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Result.Success(new ApplySeasonalCarePlanResponse(() => Convert.ToBase64String(season.RowVersion))
        {
            CropSeasonId = season.Id,
            PlanId = plan.Id,
            LifecycleVersion = plan.AppliedLifecycleVersion,
            AppliedDate = plan.CreatedDate,
            ActiveStage = activeStageDto,
            Warnings = warnings
        });
    }
}
