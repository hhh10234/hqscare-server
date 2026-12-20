using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.Features.Orchards.Common;

internal static class PlantingRowCreationHelper
{
    public static async Task<Result<PlantingRowResponse>> CreateAsync(
        IMemberOrchardRepository memberOrchardRepository,
        IZoneRepository zoneRepository,
#if NAME_KEY_DROP
        IPlantingRowRepository plantingRowRepository,
#else
        IPlantingRowLegacyCodes legacyCodes,
#endif
        IChangeHistoryRepository changeHistoryRepository,
        ICurrentUser currentUser,
        TimeProvider timeProvider,
        Guid orchardId,
        Guid zoneId,
        string rowName,
        GeoJsonLineString geometry,
        CancellationToken ct)
    {
        var orchard = await memberOrchardRepository.GetByIdAsync(orchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<PlantingRowResponse>(MemberOrchardErrors.NotFound(orchardId));
        }

        var zone = await zoneRepository.GetByIdAsync(zoneId, ct);
        if (zone is null || zone.MemberOrchardId != orchard.Id)
        {
            return Result.Failure<PlantingRowResponse>(ZoneErrors.NotFound(zoneId));
        }

        if (!GeoJsonLineStringParser.TryParse(geometry, out var lineString))
        {
            return Result.Failure<PlantingRowResponse>(PlantingRowErrors.InvalidGeometry);
        }

        var withinResult = PlantingRow.ValidateWithinZone(lineString, zone.ZonePolygon);
        if (withinResult.IsFailure)
        {
            return Result.Failure<PlantingRowResponse>(withinResult.Error);
        }

#if NAME_KEY_DROP
        var plantingRow = PlantingRow.Create(zone.Id, rowName, lineString);
        await plantingRowRepository.AddAsync(plantingRow, ct);

        var newValues = JsonSerializer.Serialize(new
        {
            plantingRow.RowName,
            RowLineGeometry = geometry
        });

        var history = ChangeHistory.Create(
            entityType: "PlantingRow",
            entityId: plantingRow.Id,
            action: "Create",
            changedFields: "RowName,RowLineGeometry",
            oldValues: null,
            newValues: newValues,
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: timeProvider.GetUtcNow());
#else
        var normalizedCode = LegacyCatalogCode.Normalize($"ROW_{Guid.NewGuid():N}");
        var plantingRow = PlantingRow.Create(zone.Id, rowName, lineString);
        await legacyCodes.AddAsync(plantingRow, normalizedCode, codeWasSupplied: false, ct);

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
#endif

        await changeHistoryRepository.AddAsync(history, ct);

        return Result.Success(new PlantingRowResponse(
            plantingRow.Id,
            plantingRow.ZoneId,
            plantingRow.RowName,
            geometry,
            () => RowVersionHelper.ToBase64(plantingRow.RowVersion)));
    }
}
