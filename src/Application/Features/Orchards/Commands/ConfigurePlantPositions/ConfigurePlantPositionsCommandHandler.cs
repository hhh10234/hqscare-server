using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;

namespace HQSCare.Application.Features.Orchards.Commands.ConfigurePlantPositions;

internal sealed class ConfigurePlantPositionsCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IPlantingRowRepository plantingRowRepository,
    IPlantPositionRepository plantPositionRepository,
    IPlantRepository plantRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<ConfigurePlantPositionsCommand, Result<ConfigurePlantPositionsResponse>>
{
    private const int MaxPositionsBudget = 2000;
    private const int MaxRowLineVertices = 200;
    private const int MaxZonePolygonVertices = 500;

    public async Task<Result<ConfigurePlantPositionsResponse>> Handle(
        ConfigurePlantPositionsCommand request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<ConfigurePlantPositionsResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        if (orchard.Status != OrchardStatus.Active)
        {
            return Result.Failure<ConfigurePlantPositionsResponse>(MemberOrchardErrors.OrchardInactive);
        }

        // Tier 2: Pre-hydration scalar hierarchy validation and vertex complexity guards
        var zoneVertexCount = await zoneRepository.GetVertexCountByIdAsync(request.ZoneId, orchard.Id, ct);
        if (!zoneVertexCount.HasValue)
        {
            return Result.Failure<ConfigurePlantPositionsResponse>(ZoneErrors.NotFound(request.ZoneId));
        }

        if (zoneVertexCount.Value > MaxZonePolygonVertices)
        {
            return Result.Failure<ConfigurePlantPositionsResponse>(PlantPositionErrors.ResourceBudgetExceeded);
        }

        var rowVertexCount = await plantingRowRepository.GetVertexCountByIdAsync(request.RowId, request.ZoneId, ct);
        if (!rowVertexCount.HasValue)
        {
            return Result.Failure<ConfigurePlantPositionsResponse>(PlantingRowErrors.NotFound(request.RowId));
        }

        if (rowVertexCount.Value > MaxRowLineVertices)
        {
            return Result.Failure<ConfigurePlantPositionsResponse>(PlantPositionErrors.ResourceBudgetExceeded);
        }

        var isGenerate = string.Equals(request.Mode, "Generate", StringComparison.OrdinalIgnoreCase);

        // Tier 3: Pre-hydration scalar position count on row
        var existingCount = await plantPositionRepository.GetCountByRowIdAsync(request.RowId, ct);

        if (isGenerate)
        {
            if (existingCount > MaxPositionsBudget)
            {
                return Result.Failure<ConfigurePlantPositionsResponse>(PlantPositionErrors.ResourceBudgetExceeded);
            }

            if (await plantRepository.HasActivePlantsOnRowAsync(request.RowId, ct))
            {
                return Result.Failure<ConfigurePlantPositionsResponse>(PlantPositionErrors.CannotRegenerateWithPlants);
            }
        }
        else // Append mode
        {
            if (existingCount > MaxPositionsBudget || existingCount + request.Count > MaxPositionsBudget)
            {
                return Result.Failure<ConfigurePlantPositionsResponse>(PlantPositionErrors.ResourceBudgetExceeded);
            }

            if (existingCount == 0)
            {
                return Result.Failure<ConfigurePlantPositionsResponse>(PlantPositionErrors.AppendRequiresExistingPositions);
            }
        }

        var zone = await zoneRepository.GetByIdWithoutRowsAsync(request.ZoneId, ct);
        if (zone is null || zone.MemberOrchardId != orchard.Id)
        {
            return Result.Failure<ConfigurePlantPositionsResponse>(ZoneErrors.NotFound(request.ZoneId));
        }

        var row = await plantingRowRepository.GetByIdAsync(request.RowId, ct);
        if (row is null || row.ZoneId != zone.Id)
        {
            return Result.Failure<ConfigurePlantPositionsResponse>(PlantingRowErrors.NotFound(request.RowId));
        }

        var existingPositions = await plantPositionRepository.GetByRowIdAsync(row.Id, ct);
        var positionsWithPlants = await plantRepository.GetPositionIdsWithPlantsByRowIdAsync(row.Id, ct);

        var layoutResult = PlantPositionLayoutCalculator.Calculate(
            request.Mode,
            request.Count,
            row.RowLineGeometry,
            zone.ZonePolygon,
            existingPositions,
            ct);

        if (layoutResult.IsFailure)
        {
            return Result.Failure<ConfigurePlantPositionsResponse>(layoutResult.Error);
        }

        var expectedToken = PlantPositionSnapshotTokenGenerator.GenerateToken(
            request.OrchardId,
            request.ZoneId,
            request.RowId,
            request.Mode,
            request.Count,
            row.RowLineGeometry,
            zone.RowVersion,
            row.RowVersion,
            existingPositions,
            layoutResult.Value.Positions,
            layoutResult.Value.SurplusPositionIds,
            ct);

        if (!string.Equals(expectedToken, request.LayoutSnapshotToken, StringComparison.Ordinal))
        {
            return Result.Failure<ConfigurePlantPositionsResponse>(PlantPositionErrors.LayoutStale);
        }

        // Exact equality check on Generate (No-op)
        if (isGenerate && existingPositions.Count == request.Count)
        {
            var isExactNoOp = true;
            for (int i = 0; i < existingPositions.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var existing = existingPositions[i];
                var candidate = layoutResult.Value.Positions[i];
                if (existing.Coordinates.X != candidate.Coordinates.X ||
                    existing.Coordinates.Y != candidate.Coordinates.Y)
                {
                    isExactNoOp = false;
                    break;
                }
            }

            if (isExactNoOp)
            {
                var noOpPositions = existingPositions.Select(p => new PlantPositionTotalStateResponse(
                    p.Id,
                    p.PositionCode,
                    new PositionCoordinates(p.Coordinates.X, p.Coordinates.Y),
                    RowVersionHelper.ToBase64(p.RowVersion),
                    positionsWithPlants.Contains(p.Id),
                    "Unchanged"
                )).ToList();

                return Result.Success(new ConfigurePlantPositionsResponse(
                    row.Id,
                    "Generate",
                    noOpPositions.Count,
                    RowVersionHelper.ToBase64(row.RowVersion),
                    noOpPositions));
            }
        }

        var now = timeProvider.GetUtcNow();
        var histories = new List<ChangeHistory>();
        var newPositions = new List<PlantPosition>();
        var totalState = new List<PlantPositionTotalStateResponse>();

        if (isGenerate)
        {
            int m = existingPositions.Count;
            int n = request.Count;
            int keptCount = Math.Min(m, n);

            // In-place updates for retained positions i = 0 .. keptCount-1
            for (int i = 0; i < keptCount; i++)
            {
                ct.ThrowIfCancellationRequested();
                var existing = existingPositions[i];
                var candidate = layoutResult.Value.Positions[i];

                if (existing.Coordinates.X != candidate.Coordinates.X ||
                    existing.Coordinates.Y != candidate.Coordinates.Y)
                {
                    var oldValues = JsonSerializer.Serialize(new
                    {
                        Coordinates = new { Longitude = existing.Coordinates.X, Latitude = existing.Coordinates.Y }
                    });

                    existing.UpdateCoordinates(candidate.Coordinates);

                    var newValues = JsonSerializer.Serialize(new
                    {
                        Coordinates = new { Longitude = candidate.Coordinates.X, Latitude = candidate.Coordinates.Y }
                    });

                    histories.Add(ChangeHistory.Create(
                        entityType: "PlantPosition",
                        entityId: existing.Id,
                        action: "Update",
                        changedFields: "Coordinates",
                        oldValues: oldValues,
                        newValues: newValues,
                        reason: null,
                        changedBy: currentUser.Id,
                        actorType: ActorType.User,
                        changedAt: now));

                    totalState.Add(new PlantPositionTotalStateResponse(
                        existing.Id,
                        existing.PositionCode,
                        new PositionCoordinates(candidate.Coordinates.X, candidate.Coordinates.Y),
                        () => RowVersionHelper.ToBase64(existing.RowVersion),
                        positionsWithPlants.Contains(existing.Id),
                        "Updated"));
                }
                else
                {
                    totalState.Add(new PlantPositionTotalStateResponse(
                        existing.Id,
                        existing.PositionCode,
                        new PositionCoordinates(existing.Coordinates.X, existing.Coordinates.Y),
                        RowVersionHelper.ToBase64(existing.RowVersion),
                        positionsWithPlants.Contains(existing.Id),
                        "Unchanged"));
                }
            }

            // Surplus tail positions when n < m: hybrid delete (Hard-delete clean, Soft-delete if historical plants exist)
            for (int i = n; i < m; i++)
            {
                ct.ThrowIfCancellationRequested();
                var surplus = existingPositions[i];
                var hasHistoricalPlants = positionsWithPlants.Contains(surplus.Id);

                var oldValues = JsonSerializer.Serialize(new
                {
                    surplus.PositionCode,
                    Coordinates = new { Longitude = surplus.Coordinates.X, Latitude = surplus.Coordinates.Y },
                    DeletionMode = hasHistoricalPlants ? "SoftDeleted" : "HardDeleted"
                });

                if (hasHistoricalPlants)
                {
                    surplus.SoftDelete(now);
                }
                else
                {
                    plantPositionRepository.Remove(surplus);
                }

                histories.Add(ChangeHistory.Create(
                    entityType: "PlantPosition",
                    entityId: surplus.Id,
                    action: "Delete",
                    changedFields: "PositionCode,Coordinates,DeletionMode",
                    oldValues: oldValues,
                    newValues: null,
                    reason: null,
                    changedBy: currentUser.Id,
                    actorType: ActorType.User,
                    changedAt: now));
            }

            // New positions when n > m: i = m .. n-1
            for (int i = m; i < n; i++)
            {
                ct.ThrowIfCancellationRequested();
                var candidate = layoutResult.Value.Positions[i];
                var newPos = PlantPosition.Create(row.Id, candidate.PositionCode, candidate.Coordinates);
                newPositions.Add(newPos);

                var newValues = JsonSerializer.Serialize(new
                {
                    newPos.PositionCode,
                    Coordinates = new { Longitude = candidate.Coordinates.X, Latitude = candidate.Coordinates.Y }
                });

                histories.Add(ChangeHistory.Create(
                    entityType: "PlantPosition",
                    entityId: newPos.Id,
                    action: "Create",
                    changedFields: "PositionCode,Coordinates",
                    oldValues: null,
                    newValues: newValues,
                    reason: null,
                    changedBy: currentUser.Id,
                    actorType: ActorType.User,
                    changedAt: now));

                totalState.Add(new PlantPositionTotalStateResponse(
                    newPos.Id,
                    newPos.PositionCode,
                    new PositionCoordinates(candidate.Coordinates.X, candidate.Coordinates.Y),
                    () => RowVersionHelper.ToBase64(newPos.RowVersion),
                    false,
                    "Created"));
            }
        }
        else // Append mode
        {
            // All existing positions remain unchanged
            foreach (var existing in existingPositions)
            {
                ct.ThrowIfCancellationRequested();
                totalState.Add(new PlantPositionTotalStateResponse(
                    existing.Id,
                    existing.PositionCode,
                    new PositionCoordinates(existing.Coordinates.X, existing.Coordinates.Y),
                    RowVersionHelper.ToBase64(existing.RowVersion),
                    positionsWithPlants.Contains(existing.Id),
                    "Unchanged"));
            }

            // New positions appended
            foreach (var candidate in layoutResult.Value.Positions.Where(p => p.ExpectedAction == "Create"))
            {
                ct.ThrowIfCancellationRequested();
                var newPos = PlantPosition.Create(row.Id, candidate.PositionCode, candidate.Coordinates);
                newPositions.Add(newPos);

                var newValues = JsonSerializer.Serialize(new
                {
                    newPos.PositionCode,
                    Coordinates = new { Longitude = candidate.Coordinates.X, Latitude = candidate.Coordinates.Y }
                });

                histories.Add(ChangeHistory.Create(
                    entityType: "PlantPosition",
                    entityId: newPos.Id,
                    action: "Create",
                    changedFields: "PositionCode,Coordinates",
                    oldValues: null,
                    newValues: newValues,
                    reason: null,
                    changedBy: currentUser.Id,
                    actorType: ActorType.User,
                    changedAt: now));

                totalState.Add(new PlantPositionTotalStateResponse(
                    newPos.Id,
                    newPos.PositionCode,
                    new PositionCoordinates(candidate.Coordinates.X, candidate.Coordinates.Y),
                    () => RowVersionHelper.ToBase64(newPos.RowVersion),
                    false,
                    "Created"));
            }
        }

        if (newPositions.Count > 0)
        {
            await plantPositionRepository.AddRangeAsync(newPositions, ct);
        }

        if (histories.Count > 0)
        {
            await changeHistoryRepository.AddRangeAsync(histories, ct);
        }

        return Result.Success(new ConfigurePlantPositionsResponse(
            row.Id,
            request.Mode,
            totalState.Count,
            () => RowVersionHelper.ToBase64(row.RowVersion),
            totalState));
    }
}
