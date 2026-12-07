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

namespace HQSCare.Application.Features.Orchards.Commands.ClearRowPlantPositions;

internal sealed class ClearRowPlantPositionsCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IPlantingRowRepository plantingRowRepository,
    IPlantPositionRepository plantPositionRepository,
    IPlantRepository plantRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<ClearRowPlantPositionsCommand, Result<ClearRowPositionsResponseDto>>
{
    public async Task<Result<ClearRowPositionsResponseDto>> Handle(
        ClearRowPlantPositionsCommand request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<ClearRowPositionsResponseDto>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        if (orchard.Status != OrchardStatus.Active)
        {
            return Result.Failure<ClearRowPositionsResponseDto>(MemberOrchardErrors.OrchardInactive);
        }

        var zone = await zoneRepository.GetByIdWithoutRowsAsync(request.ZoneId, ct);
        if (zone is null || zone.MemberOrchardId != orchard.Id)
        {
            return Result.Failure<ClearRowPositionsResponseDto>(ZoneErrors.NotFound(request.ZoneId));
        }

        var row = await plantingRowRepository.GetByIdAsync(request.RowId, ct);
        if (row is null || row.ZoneId != zone.Id)
        {
            return Result.Failure<ClearRowPositionsResponseDto>(PlantingRowErrors.NotFound(request.RowId));
        }

        if (!RowVersionHelper.TryParse(request.RowVersion, out var rowVersionBytes))
        {
            return Result.Failure<ClearRowPositionsResponseDto>(
                Error.Validation(PlantPositionValidationCodes.RowVersionInvalidFormat, "Invalid row version format."));
        }

        if (!row.RowVersion.SequenceEqual(rowVersionBytes))
        {
            return Result.Failure<ClearRowPositionsResponseDto>(CommonErrors.ConcurrencyConflict);
        }

        plantingRowRepository.SetOriginalRowVersion(row, rowVersionBytes);

        if (await plantRepository.HasActivePlantsOnRowAsync(row.Id, ct))
        {
            return Result.Failure<ClearRowPositionsResponseDto>(PlantPositionErrors.CannotClearRowWithActivePlants);
        }

        var existingPositions = await plantPositionRepository.GetByRowIdAsync(row.Id, ct);
        if (existingPositions.Count == 0)
        {
            return Result.Success(new ClearRowPositionsResponseDto(
                row.Id,
                0,
                () => RowVersionHelper.ToBase64(row.RowVersion)));
        }

        var positionsWithPlants = await plantRepository.GetPositionIdsWithPlantsByRowIdAsync(row.Id, ct);
        var now = timeProvider.GetUtcNow();
        var histories = new List<ChangeHistory>(existingPositions.Count);
        var toHardDelete = new List<PlantPosition>();

        foreach (var position in existingPositions)
        {
            ct.ThrowIfCancellationRequested();
            var hasHistoricalPlants = positionsWithPlants.Contains(position.Id);
            var deletionMode = hasHistoricalPlants ? "SoftDeleted" : "HardDeleted";

            if (hasHistoricalPlants)
            {
                position.SoftDelete(now);
            }
            else
            {
                toHardDelete.Add(position);
            }

            var oldValues = JsonSerializer.Serialize(new
            {
                position.PositionCode,
                Coordinates = new { Longitude = position.Coordinates.X, Latitude = position.Coordinates.Y },
                DeletionMode = deletionMode
            });

            histories.Add(ChangeHistory.Create(
                entityType: "PlantPosition",
                entityId: position.Id,
                action: "Delete",
                changedFields: "PositionCode,Coordinates,DeletionMode",
                oldValues: oldValues,
                newValues: null,
                reason: null,
                changedBy: currentUser.Id,
                actorType: ActorType.User,
                changedAt: now));
        }

        if (toHardDelete.Count > 0)
        {
            plantPositionRepository.RemoveRange(toHardDelete);
        }

        if (histories.Count > 0)
        {
            await changeHistoryRepository.AddRangeAsync(histories, ct);
        }

        return Result.Success(new ClearRowPositionsResponseDto(
            row.Id,
            existingPositions.Count,
            () => RowVersionHelper.ToBase64(row.RowVersion)));
    }
}
