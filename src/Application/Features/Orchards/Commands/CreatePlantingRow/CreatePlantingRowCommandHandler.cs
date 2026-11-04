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

namespace HQSCare.Application.Features.Orchards.Commands.CreatePlantingRow;

internal sealed class CreatePlantingRowCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IPlantingRowRepository plantingRowRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<CreatePlantingRowCommand, Result<PlantingRowDto>>
{
    public async Task<Result<PlantingRowDto>> Handle(
        CreatePlantingRowCommand request,
        CancellationToken ct)
    {
        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<PlantingRowDto>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        var zone = await zoneRepository.GetByIdAsync(request.ZoneId, ct);
        if (zone is null || zone.MemberOrchardId != orchard.Id)
        {
            return Result.Failure<PlantingRowDto>(ZoneErrors.NotFound(request.ZoneId));
        }

        var normalizedCode = PlantingRow.NormalizeCode(request.RowCode);
        if (await plantingRowRepository.ExistsByCodeAsync(zone.Id, normalizedCode, ct))
        {
            return Result.Failure<PlantingRowDto>(PlantingRowErrors.RowCodeAlreadyExists);
        }

        if (!GeoJsonLineStringParser.TryParse(request.RowLineGeometry, out var lineString))
        {
            return Result.Failure<PlantingRowDto>(PlantingRowErrors.InvalidGeometry);
        }

        var withinResult = PlantingRow.ValidateWithinZone(lineString, zone.ZonePolygon);
        if (withinResult.IsFailure)
        {
            return Result.Failure<PlantingRowDto>(withinResult.Error);
        }

        var plantingRow = PlantingRow.Create(zone.Id, request.RowCode, request.RowName, lineString);
        await plantingRowRepository.AddAsync(plantingRow, ct);

        var newValues = JsonSerializer.Serialize(new
        {
            plantingRow.RowCode,
            plantingRow.RowName,
            RowLineGeometry = request.RowLineGeometry
        });

        var history = ChangeHistory.Create(
            entityType: "PlantingRow",
            entityId: plantingRow.Id,
            action: "Create",
            changedFields: "RowCode,RowName,RowLineGeometry",
            oldValues: null,
            newValues: newValues,
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow());

        await changeHistoryRepository.AddAsync(history, ct);

        return Result.Success(new PlantingRowDto(
            plantingRow.Id,
            plantingRow.ZoneId,
            plantingRow.RowCode,
            plantingRow.RowName,
            request.RowLineGeometry,
            () => RowVersionHelper.ToBase64(plantingRow.RowVersion)));
    }
}
