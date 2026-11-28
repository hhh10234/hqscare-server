using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Models;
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
    IPlantingRowLegacyCodes legacyCodes,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<CreatePlantingRowCommand, Result<PlantingRowDto>>,
      IRequestHandler<CreatePlantingRowByNameCommand, Result<PlantingRowNameOptionDto>>
{
    public Task<Result<PlantingRowDto>> Handle(CreatePlantingRowCommand request, CancellationToken ct) =>
        CreateAsync(request.OrchardId, request.ZoneId, request.RowCode, request.RowName, request.RowLineGeometry, ct);

    public async Task<Result<PlantingRowNameOptionDto>> Handle(CreatePlantingRowByNameCommand request, CancellationToken ct)
    {
        var result = await CreateAsync(request.OrchardId, request.ZoneId, $"ROW_{Guid.NewGuid():N}", request.RowName, request.RowLineGeometry, ct);
        if (result.IsFailure)
        {
            return Result.Failure<PlantingRowNameOptionDto>(result.Error);
        }

        var row = result.Value;
        return Result.Success(new PlantingRowNameOptionDto(row.Id, row.ZoneId, row.RowName, row.RowLineGeometry, () => row.RowVersion));
    }

    private async Task<Result<PlantingRowDto>> CreateAsync(
        Guid orchardId, Guid zoneId, string rowCode, string rowName, GeoJsonLineStringDto geometry, CancellationToken ct)
    {
        var orchard = await memberOrchardRepository.GetByIdAsync(orchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<PlantingRowDto>(MemberOrchardErrors.NotFound(orchardId));
        }

        var zone = await zoneRepository.GetByIdAsync(zoneId, ct);
        if (zone is null || zone.MemberOrchardId != orchard.Id)
        {
            return Result.Failure<PlantingRowDto>(ZoneErrors.NotFound(zoneId));
        }

        var normalizedCode = LegacyCatalogCode.Normalize(rowCode);
        if (await legacyCodes.ExistsByCodeAsync(zone.Id, normalizedCode, ct))
        {
            return Result.Failure<PlantingRowDto>(PlantingRowErrors.RowCodeAlreadyExists);
        }

        if (!GeoJsonLineStringParser.TryParse(geometry, out var lineString))
        {
            return Result.Failure<PlantingRowDto>(PlantingRowErrors.InvalidGeometry);
        }

        var withinResult = PlantingRow.ValidateWithinZone(lineString, zone.ZonePolygon);
        if (withinResult.IsFailure)
        {
            return Result.Failure<PlantingRowDto>(withinResult.Error);
        }

        var plantingRow = PlantingRow.Create(zone.Id, rowName, lineString);
        await legacyCodes.AddAsync(plantingRow, normalizedCode, ct);

        var newValues = JsonSerializer.Serialize(new
        {
            RowCode = normalizedCode,
            plantingRow.RowName,
            RowLineGeometry = geometry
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
            normalizedCode,
            plantingRow.RowName,
            geometry,
            () => RowVersionHelper.ToBase64(plantingRow.RowVersion)));
    }
}
