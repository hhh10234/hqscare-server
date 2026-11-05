using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using NetTopologySuite.Geometries;

namespace HQSCare.Application.Features.Orchards.Commands.CorrectPlantPositionCoordinates;

internal sealed class CorrectPlantPositionCoordinatesCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IPlantingRowRepository plantingRowRepository,
    IPlantPositionRepository plantPositionRepository,
    IPlantRepository plantRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<CorrectPlantPositionCoordinatesCommand, Result<PlantPositionResponse>>
{
    private const int MaxZonePolygonVertices = 500;
    private static readonly GeometryFactory Factory = new(new PrecisionModel(), 4326);

    public async Task<Result<PlantPositionResponse>> Handle(
        CorrectPlantPositionCoordinatesCommand request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<PlantPositionResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        if (orchard.Status != OrchardStatus.Active)
        {
            return Result.Failure<PlantPositionResponse>(MemberOrchardErrors.OrchardInactive);
        }

        var zoneVertexCount = await zoneRepository.GetVertexCountByIdAsync(request.ZoneId, orchard.Id, ct);
        if (!zoneVertexCount.HasValue)
        {
            return Result.Failure<PlantPositionResponse>(ZoneErrors.NotFound(request.ZoneId));
        }

        if (zoneVertexCount.Value > MaxZonePolygonVertices)
        {
            return Result.Failure<PlantPositionResponse>(PlantPositionErrors.ResourceBudgetExceeded);
        }

        var zone = await zoneRepository.GetByIdWithoutRowsAsync(request.ZoneId, ct);
        if (zone is null || zone.MemberOrchardId != orchard.Id)
        {
            return Result.Failure<PlantPositionResponse>(ZoneErrors.NotFound(request.ZoneId));
        }

        if (!await plantingRowRepository.ExistsInZoneAsync(request.RowId, zone.Id, ct))
        {
            return Result.Failure<PlantPositionResponse>(PlantingRowErrors.NotFound(request.RowId));
        }

        var position = await plantPositionRepository.GetByIdAsync(request.PositionId, ct);
        if (position is null || position.PlantingRowId != request.RowId)
        {
            return Result.Failure<PlantPositionResponse>(PlantPositionErrors.NotFound(request.PositionId));
        }

        if (!RowVersionHelper.TryParse(request.RowVersion, out var rowVersionBytes) ||
            !position.RowVersion.SequenceEqual(rowVersionBytes))
        {
            return Result.Failure<PlantPositionResponse>(PlantPositionErrors.ConcurrencyConflict);
        }

        var newPoint = Factory.CreatePoint(new Coordinate(request.Coordinates.Longitude, request.Coordinates.Latitude));

        var withinResult = PlantPosition.ValidateWithinZone(newPoint, zone.ZonePolygon);
        if (withinResult.IsFailure)
        {
            return Result.Failure<PlantPositionResponse>(withinResult.Error);
        }

        var hasPlant = await plantRepository.HasAnyPlantByPositionIdAsync(position.Id, ct);

        // Exact Coordinate Equality No-op
        if (position.Coordinates.X == newPoint.X && position.Coordinates.Y == newPoint.Y)
        {
            return Result.Success(new PlantPositionResponse(
                position.Id,
                position.PositionCode,
                new PositionCoordinatesDto(position.Coordinates.X, position.Coordinates.Y),
                RowVersionHelper.ToBase64(position.RowVersion),
                hasPlant));
        }

        plantPositionRepository.SetOriginalRowVersion(position, rowVersionBytes);

        var oldValues = JsonSerializer.Serialize(new
        {
            Coordinates = new { Longitude = position.Coordinates.X, Latitude = position.Coordinates.Y }
        });

        position.UpdateCoordinates(newPoint);

        var newValues = JsonSerializer.Serialize(new
        {
            Coordinates = new { Longitude = newPoint.X, Latitude = newPoint.Y }
        });

        var history = ChangeHistory.Create(
            entityType: "PlantPosition",
            entityId: position.Id,
            action: "Update",
            changedFields: "Coordinates",
            oldValues: oldValues,
            newValues: newValues,
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow());

        await changeHistoryRepository.AddAsync(history, ct);

        return Result.Success(new PlantPositionResponse(
            position.Id,
            position.PositionCode,
            new PositionCoordinatesDto(newPoint.X, newPoint.Y),
            () => RowVersionHelper.ToBase64(position.RowVersion),
            hasPlant));
    }
}
