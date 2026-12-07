using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Commands.DeletePlantPosition;

internal sealed class DeletePlantPositionCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IPlantingRowRepository plantingRowRepository,
    IPlantPositionRepository plantPositionRepository,
    IPlantRepository plantRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<DeletePlantPositionCommand, Result<DeletePlantPositionResponseDto>>
{
    public async Task<Result<DeletePlantPositionResponseDto>> Handle(
        DeletePlantPositionCommand request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<DeletePlantPositionResponseDto>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        if (orchard.Status != OrchardStatus.Active)
        {
            return Result.Failure<DeletePlantPositionResponseDto>(MemberOrchardErrors.OrchardInactive);
        }

        var zone = await zoneRepository.GetByIdWithoutRowsAsync(request.ZoneId, ct);
        if (zone is null || zone.MemberOrchardId != orchard.Id)
        {
            return Result.Failure<DeletePlantPositionResponseDto>(ZoneErrors.NotFound(request.ZoneId));
        }

        if (!await plantingRowRepository.ExistsInZoneAsync(request.RowId, zone.Id, ct))
        {
            return Result.Failure<DeletePlantPositionResponseDto>(PlantingRowErrors.NotFound(request.RowId));
        }

        var position = await plantPositionRepository.GetByIdAsync(request.PositionId, ct);
        if (position is null || position.PlantingRowId != request.RowId)
        {
            return Result.Failure<DeletePlantPositionResponseDto>(PlantPositionErrors.NotFound(request.PositionId));
        }

        if (!RowVersionHelper.TryParse(request.RowVersion, out var rowVersionBytes))
        {
            return Result.Failure<DeletePlantPositionResponseDto>(
                Error.Validation(PlantPositionValidationCodes.RowVersionInvalidFormat, "Invalid row version format."));
        }

        if (!position.RowVersion.SequenceEqual(rowVersionBytes))
        {
            return Result.Failure<DeletePlantPositionResponseDto>(PlantPositionErrors.ConcurrencyConflict);
        }

        plantPositionRepository.SetOriginalRowVersion(position, rowVersionBytes);

        var activePlant = await plantRepository.GetActiveByPositionIdAsync(position.Id, ct);
        if (activePlant is not null)
        {
            return Result.Failure<DeletePlantPositionResponseDto>(PlantPositionErrors.CannotDeleteWithActivePlant);
        }

        var hasHistoricalPlants = await plantRepository.HasAnyPlantByPositionIdAsync(position.Id, ct);
        var currentCount = await plantPositionRepository.GetCountByRowIdAsync(request.RowId, ct);
        var now = timeProvider.GetUtcNow();

        var deletionMode = hasHistoricalPlants ? "SoftDeleted" : "HardDeleted";
        if (hasHistoricalPlants)
        {
            position.SoftDelete(now);
        }
        else
        {
            plantPositionRepository.Remove(position);
        }

        var oldValues = JsonSerializer.Serialize(new
        {
            position.PositionCode,
            Coordinates = new { Longitude = position.Coordinates.X, Latitude = position.Coordinates.Y },
            DeletionMode = deletionMode
        });

        var history = ChangeHistory.Create(
            entityType: "PlantPosition",
            entityId: position.Id,
            action: "Delete",
            changedFields: "PositionCode,Coordinates,DeletionMode",
            oldValues: oldValues,
            newValues: null,
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: now);

        await changeHistoryRepository.AddAsync(history, ct);

        return Result.Success(new DeletePlantPositionResponseDto(
            position.Id,
            deletionMode,
            Math.Max(0, currentCount - 1)));
    }
}
