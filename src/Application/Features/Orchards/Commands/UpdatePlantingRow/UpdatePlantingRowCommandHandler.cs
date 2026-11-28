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

namespace HQSCare.Application.Features.Orchards.Commands.UpdatePlantingRow;

internal sealed class UpdatePlantingRowCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IPlantingRowRepository plantingRowRepository,
    IPlantingRowLegacyCodes legacyCodes,
    IChangeHistoryRepository changeHistoryRepository,
    IGeodeticDistanceCalculator distanceCalculator,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<UpdatePlantingRowCommand, Result<UpdatePlantingRowResponseDto>>
{
    public async Task<Result<UpdatePlantingRowResponseDto>> Handle(
        UpdatePlantingRowCommand request,
        CancellationToken ct)
    {
        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<UpdatePlantingRowResponseDto>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var zone = await zoneRepository.GetByIdAsync(request.ZoneId, ct);
        if (zone is null || zone.MemberOrchardId != orchard.Id)
        {
            return Result.Failure<UpdatePlantingRowResponseDto>(ZoneErrors.NotFound(request.ZoneId));
        }

        var row = await plantingRowRepository.GetByIdAsync(request.RowId, ct);
        if (row is null || row.ZoneId != zone.Id)
        {
            return Result.Failure<UpdatePlantingRowResponseDto>(PlantingRowErrors.NotFound(request.RowId));
        }

        if (!RowVersionHelper.TryParse(request.RowVersion, out var rowVersionBytes))
        {
            return Result.Failure<UpdatePlantingRowResponseDto>(
                Error.Validation(PlantingRowValidationCodes.RowVersionInvalidFormat, "Invalid row version format."));
        }

        plantingRowRepository.SetOriginalRowVersion(row, rowVersionBytes);

        if (!GeoJsonLineStringParser.TryParse(request.RowLineGeometry, out var newLineString))
        {
            return Result.Failure<UpdatePlantingRowResponseDto>(PlantingRowErrors.InvalidGeometry);
        }

        var withinResult = PlantingRow.ValidateWithinZone(newLineString, zone.ZonePolygon);
        if (withinResult.IsFailure)
        {
            return Result.Failure<UpdatePlantingRowResponseDto>(withinResult.Error);
        }

        var positions = row.Positions.Select(p => (p.Id, p.PositionCode, p.Coordinates)).ToList();
        var distanceCalcResult = await distanceCalculator.CalculateDistancesAsync(newLineString, positions, ct);
        if (distanceCalcResult.IsFailure)
        {
            return Result.Failure<UpdatePlantingRowResponseDto>(distanceCalcResult.Error);
        }

        var farPositions = distanceCalcResult.Value
            .Where(p => p.IsFar)
            .Select(p => new FarPlantPositionDto(
                p.PositionId,
                p.PositionCode,
                new GeoJsonPointDto("Point", [p.Coordinates.X, p.Coordinates.Y]),
                Math.Round(p.DistanceMeters, 4)))
            .ToList();

        var hasFarPositions = farPositions.Count > 0;

        var oldValues = JsonSerializer.Serialize(new
        {
            row.RowName,
            RowLineGeometry = GeoJsonLineStringParser.FromLineString(row.RowLineGeometry)
        });

        row.UpdateDetails(request.RowName);

        var updateGeoResult = row.UpdateGeometry(newLineString);
        if (updateGeoResult.IsFailure)
        {
            return Result.Failure<UpdatePlantingRowResponseDto>(updateGeoResult.Error);
        }

        var newValues = JsonSerializer.Serialize(new
        {
            row.RowName,
            RowLineGeometry = request.RowLineGeometry
        });

        var history = ChangeHistory.Create(
            entityType: "PlantingRow",
            entityId: row.Id,
            action: "Update",
            changedFields: "RowName,RowLineGeometry",
            oldValues: oldValues,
            newValues: newValues,
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow());

        await changeHistoryRepository.AddAsync(history, ct);

        return Result.Success(new UpdatePlantingRowResponseDto(
            row.Id,
            row.ZoneId,
            legacyCodes.GetTrackedCode(row),
            row.RowName,
            request.RowLineGeometry,
            () => RowVersionHelper.ToBase64(row.RowVersion),
            hasFarPositions,
            farPositions));
    }
}
