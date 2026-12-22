using System.Text.Json;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using NetTopologySuite.Geometries;

namespace HQSCare.Application.Features.Orchards.Common;

internal sealed record ZoneRowPersistSpec(
    string RowName,
    LineString RowLineGeometry,
    IReadOnlyList<(int PositionCode, Point Coordinates)> Positions);

internal static class ZoneRowLayoutPersistenceHelper
{
    public static async Task<Domain.Common.Result<(IReadOnlyList<AutoGenerateCreatedRowResponse> Rows, int TotalPositionCount)>> PersistRowsAndPositionsAsync(
        Zone targetZone,
        IReadOnlyList<ZoneRowPersistSpec> specs,
#if !NAME_KEY_DROP
        IPlantingRowLegacyCodes legacyCodes,
#endif
        IPlantingRowRepository plantingRowRepository,
        IPlantPositionRepository plantPositionRepository,
        IChangeHistoryRepository changeHistoryRepository,
        Guid userId,
        DateTimeOffset now,
        CancellationToken ct)
    {
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var spec in specs)
        {
            if (!seenNames.Add(spec.RowName.Trim()))
            {
                return Domain.Common.Result.Failure<(IReadOnlyList<AutoGenerateCreatedRowResponse>, int)>(
                    PlantingRowErrors.NameAlreadyExists);
            }
        }

        var existingRows = await plantingRowRepository.GetByZoneIdAsync(targetZone.Id, ct);
        if (existingRows.Any(r => seenNames.Contains(r.RowName.Trim())))
        {
            return Domain.Common.Result.Failure<(IReadOnlyList<AutoGenerateCreatedRowResponse>, int)>(
                PlantingRowErrors.NameAlreadyExists);
        }

        var createdRowDtos = new List<AutoGenerateCreatedRowResponse>(specs.Count);
        var allPositions = new List<PlantPosition>();
        var histories = new List<ChangeHistory>();

        foreach (var spec in specs)
        {
            ct.ThrowIfCancellationRequested();

            var row = PlantingRow.Create(targetZone.Id, spec.RowName, spec.RowLineGeometry);
            var rowDtoGeom = GeoJsonLineStringParser.FromLineString(spec.RowLineGeometry)!;

#if NAME_KEY_DROP
            await plantingRowRepository.AddAsync(row, ct);

            var rowNewValues = JsonSerializer.Serialize(new
            {
                row.RowName,
                RowLineGeometry = rowDtoGeom
            });

            histories.Add(ChangeHistory.Create(
                entityType: "PlantingRow",
                entityId: row.Id,
                action: "Create",
                changedFields: "RowName,RowLineGeometry",
                oldValues: null,
                newValues: rowNewValues,
                reason: null,
                changedBy: userId,
                actorType: ActorType.User,
                changedAt: now));
#else
            var normalizedCode = LegacyCatalogCode.Normalize($"ROW_{Guid.NewGuid():N}");
            await legacyCodes.AddAsync(row, normalizedCode, codeWasSupplied: false, ct);

            var rowNewValues = JsonSerializer.Serialize(new
            {
                RowCode = normalizedCode,
                row.RowName,
                RowLineGeometry = rowDtoGeom
            });

            histories.Add(ChangeHistory.Create(
                entityType: "PlantingRow",
                entityId: row.Id,
                action: "Create",
                changedFields: "RowCode,RowName,RowLineGeometry",
                oldValues: null,
                newValues: rowNewValues,
                reason: null,
                changedBy: userId,
                actorType: ActorType.User,
                changedAt: now));
#endif

            foreach (var (positionCode, point) in spec.Positions)
            {
                var pos = PlantPosition.Create(row.Id, positionCode, point);
                allPositions.Add(pos);

                var posNewValues = JsonSerializer.Serialize(new
                {
                    pos.PositionCode,
                    Coordinates = new { Longitude = point.X, Latitude = point.Y }
                });

                histories.Add(ChangeHistory.Create(
                    entityType: "PlantPosition",
                    entityId: pos.Id,
                    action: "Create",
                    changedFields: "PositionCode,Coordinates",
                    oldValues: null,
                    newValues: posNewValues,
                    reason: null,
                    changedBy: userId,
                    actorType: ActorType.User,
                    changedAt: now));
            }

            createdRowDtos.Add(new AutoGenerateCreatedRowResponse(
                row.Id,
                row.ZoneId,
                row.RowName,
                rowDtoGeom,
                () => RowVersionHelper.ToBase64(row.RowVersion),
                spec.Positions.Count));
        }

        if (allPositions.Count > 0)
        {
            await plantPositionRepository.AddRangeAsync(allPositions, ct);
        }

        if (histories.Count > 0)
        {
            await changeHistoryRepository.AddRangeAsync(histories, ct);
        }

        return Domain.Common.Result.Success<(IReadOnlyList<AutoGenerateCreatedRowResponse>, int)>(
            (createdRowDtos, allPositions.Count));
    }
}
