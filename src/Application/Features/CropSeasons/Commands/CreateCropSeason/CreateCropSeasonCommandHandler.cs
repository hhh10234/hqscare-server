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
    IProtocolAdoptionRepository protocolAdoptionRepository)
    : IRequestHandler<CreateCropSeasonCommand, Result<CreateCropSeasonResponse>>
{
    public async Task<Result<CreateCropSeasonResponse>> Handle(
        CreateCropSeasonCommand request,
        CancellationToken cancellationToken)
    {
        var memberOrchardId = request.MemberOrchardId!.Value;
        var orchard = await memberOrchardRepository.GetByIdAsync(memberOrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<CreateCropSeasonResponse>(MemberOrchardErrors.NotFound(memberOrchardId));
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
            var zoneOrchard = await memberOrchardRepository.GetByIdAsync(zone.MemberOrchardId, cancellationToken);
            if (zoneOrchard is null || zoneOrchard.OwnerId != currentUser.Id)
            {
                return Result.Failure<CreateCropSeasonResponse>(ZoneErrors.NotFound(zoneId));
            }

            return Result.Failure<CreateCropSeasonResponse>(CropSeasonErrors.CrossOrchardExpense);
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
        if (orchard.Status != OrchardStatus.Active || !ProtocolEligibility.IsDelivered(baselineLifecycle, adoption))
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
        await cropSeasonRepository.AddAsync(season, cancellationToken);

        var newValues = JsonSerializer.Serialize(new
        {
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

        return Result.Success(new CreateCropSeasonResponse(() => Convert.ToBase64String(season.RowVersion))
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
}
