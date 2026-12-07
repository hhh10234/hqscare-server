using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.CropSeasons.DTOs;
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
    IProtocolAdoptionRepository? protocolAdoptionRepository = null)
    : IRequestHandler<CreateCropSeasonCommand, Result<CreateCropSeasonResponseDto>>
{
    public async Task<Result<CreateCropSeasonResponseDto>> Handle(
        CreateCropSeasonCommand request,
        CancellationToken cancellationToken)
    {
        var memberOrchardId = request.MemberOrchardId!.Value;
        var orchard = await memberOrchardRepository.GetByIdAsync(memberOrchardId, cancellationToken);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<CreateCropSeasonResponseDto>(MemberOrchardErrors.NotFound(memberOrchardId));
        }

        var varietyId = request.VarietyId!.Value;
        var variety = await varietyQueries.GetByIdAsync(varietyId, cancellationToken);
        if (variety is null)
        {
            return Result.Failure<CreateCropSeasonResponseDto>(VarietyErrors.NotFound(varietyId));
        }

        var zoneId = request.ZoneId!.Value;
        var zone = await zoneRepository.GetByIdAsync(zoneId, cancellationToken);
        if (zone is null)
        {
            return Result.Failure<CreateCropSeasonResponseDto>(ZoneErrors.NotFound(zoneId));
        }

        if (zone.MemberOrchardId != memberOrchardId)
        {
            var zoneOrchard = await memberOrchardRepository.GetByIdAsync(zone.MemberOrchardId, cancellationToken);
            if (zoneOrchard is null || zoneOrchard.OwnerId != currentUser.Id)
            {
                return Result.Failure<CreateCropSeasonResponseDto>(ZoneErrors.NotFound(zoneId));
            }

            return Result.Failure<CreateCropSeasonResponseDto>(CropSeasonErrors.CrossOrchardExpense);
        }

        var baselineLifecycleId = request.BaselineLifecycleId!.Value;
        var baselineLifecycle = await varietyLifecycleRepository.GetWithStagesByIdAsync(baselineLifecycleId, cancellationToken);
        if (baselineLifecycle is null)
        {
            return Result.Failure<CreateCropSeasonResponseDto>(VarietyLifecycleErrors.NotFound(baselineLifecycleId));
        }

        if (baselineLifecycle.Status != ProtocolLifecycleStatus.Published)
        {
            return Result.Failure<CreateCropSeasonResponseDto>(CropSeasonErrors.ProtocolNotPublished);
        }

        if (baselineLifecycle.ScopeType == ProtocolScopeType.DesignatedOrchards && protocolAdoptionRepository is not null)
        {
            var adoption = await protocolAdoptionRepository.GetByLifecycleAndOrchardAsync(
                baselineLifecycle.Id,
                orchard.Id,
                cancellationToken);
            if (adoption is null)
            {
                return Result.Failure<CreateCropSeasonResponseDto>(CropSeasonErrors.ProtocolScopeExcluded);
            }
        }

        var hasActiveSeason = await cropSeasonRepository.HasActiveSeasonAsync(zoneId, varietyId, cancellationToken);
        if (hasActiveSeason)
        {
            return Result.Failure<CreateCropSeasonResponseDto>(CropSeasonErrors.ActiveSeasonAlreadyExists);
        }

        var hasActivePlants = await cropSeasonQueries.HasActivePlantsInZoneAsync(zoneId, varietyId, cancellationToken);
        if (!hasActivePlants)
        {
            return Result.Failure<CreateCropSeasonResponseDto>(CropSeasonErrors.NoActivePlantsInZone);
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
            return Result.Failure<CreateCropSeasonResponseDto>(seasonResult.Error);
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

        return Result.Success(new CreateCropSeasonResponseDto(() => Convert.ToBase64String(season.RowVersion))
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
