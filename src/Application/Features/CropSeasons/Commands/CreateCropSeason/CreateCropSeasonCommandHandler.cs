using HQSCare.Application.Features.CareTasks.Common;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Domain.Constants;
using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Time;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Application.Features.Varieties;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.CropSeasons.Commands.CreateCropSeason;

internal sealed class CreateCropSeasonCommandHandler(
    ICropSeasonRepository cropSeasonRepository,
    ICropSeasonQueries cropSeasonQueries,
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IVarietyQueries varietyQueries,
    IVarietyLifecycleRepository varietyLifecycleRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    IClientIpProvider clientIpProvider,
    IProtocolAdoptionRepository protocolAdoptionRepository,
    PendingCareTaskMaterializer? materializer = null,
    INotificationRepository? notifications = null,
    IUserRepository? users = null,
    IOpeningLedger? ledger = null)
    : IRequestHandler<CreateCropSeasonCommand, Result<CreateCropSeasonResponse>>
{
    public async Task<Result<CreateCropSeasonResponse>> Handle(
        CreateCropSeasonCommand request,
        CancellationToken cancellationToken)
    {
        if (!SeasonAuthority.CanManage(currentUser))
        {
            return Result.Failure<CreateCropSeasonResponse>(SeasonAuthority.Forbidden);
        }

        var memberOrchardId = request.MemberOrchardId!.Value;
        var orchard = await memberOrchardRepository.GetByIdAsync(memberOrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId is null)
        {
            return Result.Failure<CreateCropSeasonResponse>(MemberOrchardErrors.NotFound(memberOrchardId));
        }

        if (users is not null && (request.RecipientId != orchard.OwnerId
            || await users.GetByIdAsync(orchard.OwnerId.Value, cancellationToken) is not
                { IsActive: true, IsDeleted: false, Role: Roles.OrchardOwner }))
        {
            return Result.Failure<CreateCropSeasonResponse>(CommonErrors.ConcurrencyConflict);
        }

        var payload = JsonSerializer.Serialize(request);
        if (ledger is not null && request.RequestId is Guid key)
        {
            var prior = await ledger.FindAsync(key, cancellationToken);
            if (prior is not null)
            {
                var existing = await cropSeasonRepository.GetByIdAsync(prior.CropSeasonId, cancellationToken);
                return prior.Kind == "opening" && prior.RecordedBy == currentUser.Id && prior.Payload == payload && existing is not null
                    ? Response(existing) : Result.Failure<CreateCropSeasonResponse>(CommonErrors.ConcurrencyConflict);
            }
        }

        var varietyId = request.VarietyId!.Value;
        var variety = await varietyQueries.GetByIdAsync(varietyId, cancellationToken);
        if (variety is null)
        {
            return Result.Failure<CreateCropSeasonResponse>(VarietyErrors.NotFound(varietyId));
        }

        var zoneId = request.ZoneId!.Value;
        var zone = await zoneRepository.GetByIdAsync(zoneId, cancellationToken);
        if (zone is null)
        {
            return Result.Failure<CreateCropSeasonResponse>(ZoneErrors.NotFound(zoneId));
        }

        if (zone.MemberOrchardId != memberOrchardId)
        {
            return Result.Failure<CreateCropSeasonResponse>(ZoneErrors.NotFound(zoneId));
        }

        var baselineLifecycleId = request.BaselineLifecycleId!.Value;
        if (!await varietyLifecycleRepository.IsVisibleToOrchardAsync(baselineLifecycleId, orchard.Id, cancellationToken))
        {
            return Result.Failure<CreateCropSeasonResponse>(VarietyLifecycleErrors.NotFound(baselineLifecycleId));
        }

        var baselineLifecycle = await varietyLifecycleRepository.GetWithStagesByIdAsync(baselineLifecycleId, cancellationToken);
        if (baselineLifecycle is null)
        {
            return Result.Failure<CreateCropSeasonResponse>(VarietyLifecycleErrors.NotFound(baselineLifecycleId));
        }

        var today = timeProvider.GetVietnamToday();
        var eligibility = ProtocolEligibility.CheckEffectiveDate(baselineLifecycle, today);
        if (eligibility.IsFailure)
        {
            return Result.Failure<CreateCropSeasonResponse>(eligibility.Error);
        }

        var adoption = await protocolAdoptionRepository.GetByLifecycleAndOrchardAsync(
            baselineLifecycle.Id, orchard.Id, cancellationToken);
        if (orchard.Status != OrchardStatus.Active || !ProtocolEligibility.HasAssignment(baselineLifecycle, adoption, orchard.Id))
        {
            return Result.Failure<CreateCropSeasonResponse>(CropSeasonErrors.ProtocolScopeExcluded);
        }

        var current = await varietyLifecycleRepository.CheckCurrentForOrchardAsync(baselineLifecycle, orchard.Id, today, cancellationToken);
        if (current.IsFailure)
        {
            return Result.Failure<CreateCropSeasonResponse>(current.Error);
        }

        var hasActiveSeason = await cropSeasonRepository.HasActiveSeasonAsync(zoneId, varietyId, cancellationToken);
        if (hasActiveSeason)
        {
            return Result.Failure<CreateCropSeasonResponse>(CropSeasonErrors.ActiveSeasonAlreadyExists);
        }

        var hasActivePlants = await cropSeasonQueries.HasActivePlantsInZoneAsync(zoneId, varietyId, cancellationToken);
        if (!hasActivePlants)
        {
            return Result.Failure<CreateCropSeasonResponse>(CropSeasonErrors.NoActivePlantsInZone);
        }

        var seasonResult = CropSeason.Create(
            zoneId,
            varietyId,
            request.CurrentLifecycleStageId!.Value,
            baselineLifecycleId,
            request.InitialSeasonalStageId!.Value,
            request.SeasonName!,
            request.StartDate!.Value,
            request.EndDate,
            baselineLifecycle,
            zone);

        if (seasonResult.IsFailure)
        {
            return Result.Failure<CreateCropSeasonResponse>(seasonResult.Error);
        }

        var season = seasonResult.Value;
        if (request.StartDate != today || request.RequestId == Guid.Empty)
        {
            return Result.Failure<CreateCropSeasonResponse>(CropSeasonErrors.InvalidDates);
        }

        var estimate = season.SetExpectedYield(request.ExpectedYieldKg, request.ExpectedHarvestFrom, request.ExpectedHarvestTo);
        if (estimate.IsFailure)
        {
            return Result.Failure<CreateCropSeasonResponse>(estimate.Error);
        }

        var stages = baselineLifecycle.Stages.Single(l => l.Id == season.CurrentLifecycleStageId).SeasonalStages;
        var first = stages.Single(stage => stage.Id == season.InitialSeasonalStageId);
        if (request.OneTimeDates?.Keys.Any(id => !first.CareActions.Any(action =>
                action.Id == id && action.Recurrence == CareActionRecurrence.OneTime)) == true
            || request.ExpectedReviewDates?.Keys.Any(id => !stages.Any(stage => stage.Id == id)) == true)
        {
            return Result.Failure<CreateCropSeasonResponse>(CropSeasonErrors.InvalidDates);
        }

        var plan = season.ApplyCarePlan(baselineLifecycle, today, request.OneTimeDates,
            request.ExpectedReviewDates, adoption!.Id, orchard.OwnerId.Value);
        if (plan.IsFailure)
        {
            return Result.Failure<CreateCropSeasonResponse>(plan.Error);
        }

        var now = timeProvider.GetUtcNow();
        var active = season.Stages.Single(stage => stage.Status == CropSeasonStageStatus.Active);
        await cropSeasonRepository.AddAsync(season, cancellationToken);
        adoption.MarkSeasonApplied(season.Id);
        if (materializer is not null)
        {
            var tasks = await materializer.MaterializeAsync(orchard.Id, season.Id, active, active.ExpectedCares, now, cancellationToken);
            if (tasks.IsFailure)
            {
                return Result.Failure<CreateCropSeasonResponse>(tasks.Error);
            }
        }

        if (notifications is not null)
        {
            await notifications.AddAsync(Notification.Create(orchard.OwnerId.Value, "SeasonPlanAssigned",
                $"Care plan for {season.SeasonName} starts on {today:yyyy-MM-dd}.", now,
                referenceRecordType: RecordTypeWhitelist.CropSeason, referenceRecordId: season.Id,
                deduplicationKey: $"season-plan:{season.Id}"), cancellationToken);
            if (adoption.AdoptionStatus == ProtocolAdoptionStatus.PendingAcknowledgment)
            {
                await notifications.AddAsync(Notification.Create(currentUser.Id, "SeasonAcknowledgmentPending",
                    $"{season.SeasonName} · Awaiting orchard owner acknowledgment", now,
                    referenceRecordType: RecordTypeWhitelist.CropSeason, referenceRecordId: season.Id,
                    deduplicationKey: $"season-ack-pending:{season.Id}"), cancellationToken);
            }
        }

        if (request.RequestId is Guid requestId)
        {
            ledger?.Add(SeasonOperation.Record(season.Id, requestId, currentUser.Id, now, "opening", payload, plan.Value.Id.ToString()));
        }

        var newValues = JsonSerializer.Serialize(new
        {
            PlanId = plan.Value.Id,
            orchard.OwnerId,
            season.ExpectedYieldKg,
            season.ExpectedHarvestFrom,
            season.ExpectedHarvestTo,
            zoneId = season.ZoneId,
            varietyId = season.VarietyId,
            currentLifecycleStageId = season.CurrentLifecycleStageId,
            baselineLifecycleId = season.BaselineLifecycleId,
            initialSeasonalStageId = season.InitialSeasonalStageId,
            seasonName = season.SeasonName,
            startDate = season.StartDate,
            endDate = season.EndDate,
            status = season.Status.ToString()
        });

        var history = ChangeHistory.Create(
            entityType: "CropSeason",
            entityId: season.Id,
            action: "Create",
            changedFields: null,
            oldValues: null,
            newValues: newValues,
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow(),
            clientIp: clientIpProvider.ClientIp);

        await changeHistoryRepository.AddAsync(history, cancellationToken);

        return Response(season);
    }

    private static Result<CreateCropSeasonResponse> Response(CropSeason season) =>
        Result.Success(new CreateCropSeasonResponse(() => Convert.ToBase64String(season.RowVersion))
        {
            Id = season.Id,
            SeasonName = season.SeasonName,
            Status = season.Status.ToString(),
            StartDate = season.StartDate,
            EndDate = season.EndDate,
            InitialSeasonalStageId = season.InitialSeasonalStageId,
            BaselineLifecycleId = season.BaselineLifecycleId
        });
}
