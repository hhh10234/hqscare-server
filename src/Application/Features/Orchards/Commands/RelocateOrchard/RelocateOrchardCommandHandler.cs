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

namespace HQSCare.Application.Features.Orchards.Commands.RelocateOrchard;

internal sealed class RelocateOrchardCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IPlantingRowRepository plantingRowRepository,
    IOrchardLayoutSnapshotService snapshotService,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<RelocateOrchardCommand, Result<RelocateOrchardResponse>>
{
    public async Task<Result<RelocateOrchardResponse>> Handle(
        RelocateOrchardCommand request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<RelocateOrchardResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        if (orchard.Status != OrchardStatus.Active)
        {
            return Result.Failure<RelocateOrchardResponse>(MemberOrchardErrors.OrchardInactive);
        }

        if (orchard.Boundary is null)
        {
            return Result.Failure<RelocateOrchardResponse>(MemberOrchardErrors.BoundaryRequiredForRelocation);
        }

        if (!RowVersionHelper.TryParse(request.BoundaryRowVersion, out var rowVersionBytes))
        {
            return Result.Failure<RelocateOrchardResponse>(CommonErrors.ConcurrencyConflict);
        }

        if (!orchard.RowVersion.SequenceEqual(rowVersionBytes))
        {
            return Result.Failure<RelocateOrchardResponse>(CommonErrors.ConcurrencyConflict);
        }

        memberOrchardRepository.SetOriginalRowVersion(orchard, rowVersionBytes);

        var oldCentroid = orchard.Boundary.Centroid;
        var affineResult = OrchardSpatialTransformHelper.CreateAffineTranslation(
            oldCentroid.X,
            oldCentroid.Y,
            request.TargetCenter.Longitude,
            request.TargetCenter.Latitude);

        if (affineResult.IsFailure)
        {
            return Result.Failure<RelocateOrchardResponse>(affineResult.Error);
        }

        var affine = affineResult.Value;
        var newBoundaryResult = OrchardSpatialTransformHelper.TransformPolygonAndSnap(
            orchard.Boundary,
            affine,
            containerPolygon: null,
            MemberOrchardErrors.InvalidBoundaryGeometry);

        if (newBoundaryResult.IsFailure)
        {
            return Result.Failure<RelocateOrchardResponse>(newBoundaryResult.Error);
        }

        var newBoundary = newBoundaryResult.Value;
        if (await memberOrchardRepository.HasConflictingBoundaryAsync(orchard.Id, newBoundary, ct))
        {
            return Result.Failure<RelocateOrchardResponse>(MemberOrchardErrors.BoundaryOverlapsAnotherOrchard);
        }

        var now = timeProvider.GetUtcNow();

        // Capture pre-relocate system snapshot BEFORE mutating any coordinates.
        var snapshotResult = await snapshotService.CaptureAndStageSnapshotAsync(
            orchard.Id,
            $"Auto-captured before relocate ({now:yyyy-MM-dd HH:mm})",
            notes: null,
            OrchardLayoutVersion.SourceTypeAutoBeforeRelocate,
            cropSeasonId: null,
            cropSeasonName: null,
            currentUser.Id,
            now,
            ct);

        if (snapshotResult.IsFailure)
        {
            return Result.Failure<RelocateOrchardResponse>(snapshotResult.Error);
        }

        var zones = await zoneRepository.GetByMemberOrchardIdAsync(orchard.Id, ct);
        var histories = new List<ChangeHistory>();

        var oldBoundaryJson = GeoJsonPolygonParser.FromPolygon(orchard.Boundary);
        var newBoundaryJson = GeoJsonPolygonParser.FromPolygon(newBoundary)!;

        var boundaryUpdate = orchard.UpdateBoundary(newBoundary);
        if (boundaryUpdate.IsFailure)
        {
            return Result.Failure<RelocateOrchardResponse>(boundaryUpdate.Error);
        }

        histories.Add(ChangeHistory.Create(
            entityType: "MemberOrchard",
            entityId: orchard.Id,
            action: "Update",
            changedFields: "Boundary",
            oldValues: JsonSerializer.Serialize(new { Boundary = oldBoundaryJson }),
            newValues: JsonSerializer.Serialize(new { Boundary = newBoundaryJson }),
            reason: null,
            changedBy: currentUser.Id,
            actorType: ActorType.User,
            changedAt: now));

        var relocatedRowCount = 0;
        var relocatedPositionCount = 0;

        foreach (var zone in zones)
        {
            ct.ThrowIfCancellationRequested();

            var newZoneResult = OrchardSpatialTransformHelper.TransformPolygonAndSnap(
                zone.ZonePolygon,
                affine,
                newBoundary,
                MemberOrchardErrors.InvalidBoundaryGeometry);

            if (newZoneResult.IsFailure)
            {
                return Result.Failure<RelocateOrchardResponse>(newZoneResult.Error);
            }

            var newZonePolygon = newZoneResult.Value;
            var oldZoneJson = GeoJsonPolygonParser.FromPolygon(zone.ZonePolygon);
            var newZoneJson = GeoJsonPolygonParser.FromPolygon(newZonePolygon)!;

            var zoneUpdate = zone.RelocatePolygon(newZonePolygon);
            if (zoneUpdate.IsFailure)
            {
                return Result.Failure<RelocateOrchardResponse>(zoneUpdate.Error);
            }

            histories.Add(ChangeHistory.Create(
                entityType: "Zone",
                entityId: zone.Id,
                action: "Update",
                changedFields: "ZonePolygon",
                oldValues: JsonSerializer.Serialize(new { ZonePolygon = oldZoneJson }),
                newValues: JsonSerializer.Serialize(new { ZonePolygon = newZoneJson }),
                reason: null,
                changedBy: currentUser.Id,
                actorType: ActorType.User,
                changedAt: now));

            var rows = await plantingRowRepository.GetByZoneIdAsync(zone.Id, ct);
            foreach (var row in rows)
            {
                ct.ThrowIfCancellationRequested();

                var newRowLineResult = OrchardSpatialTransformHelper.TransformLineStringAndSnap(
                    row.RowLineGeometry,
                    affine,
                    newZonePolygon,
                    MemberOrchardErrors.InvalidBoundaryGeometry);

                if (newRowLineResult.IsFailure)
                {
                    return Result.Failure<RelocateOrchardResponse>(newRowLineResult.Error);
                }

                var newRowLine = newRowLineResult.Value;
                var oldRowJson = GeoJsonLineStringParser.FromLineString(row.RowLineGeometry);
                var newRowJson = GeoJsonLineStringParser.FromLineString(newRowLine)!;

                var rowUpdate = row.UpdateGeometry(newRowLine);
                if (rowUpdate.IsFailure)
                {
                    return Result.Failure<RelocateOrchardResponse>(rowUpdate.Error);
                }

                relocatedRowCount++;
                histories.Add(ChangeHistory.Create(
                    entityType: "PlantingRow",
                    entityId: row.Id,
                    action: "Update",
                    changedFields: "RowLineGeometry",
                    oldValues: JsonSerializer.Serialize(new { RowLineGeometry = oldRowJson }),
                    newValues: JsonSerializer.Serialize(new { RowLineGeometry = newRowJson }),
                    reason: null,
                    changedBy: currentUser.Id,
                    actorType: ActorType.User,
                    changedAt: now));

                foreach (var pos in row.Positions)
                {
                    ct.ThrowIfCancellationRequested();

                    var newPointResult = OrchardSpatialTransformHelper.TransformPointAndSnap(
                        pos.Coordinates,
                        affine,
                        newZonePolygon,
                        MemberOrchardErrors.InvalidBoundaryGeometry);

                    if (newPointResult.IsFailure)
                    {
                        return Result.Failure<RelocateOrchardResponse>(newPointResult.Error);
                    }

                    var newPoint = newPointResult.Value;
                    var oldCoord = pos.Coordinates;

                    var posUpdate = pos.UpdateCoordinates(newPoint);
                    if (posUpdate.IsFailure)
                    {
                        return Result.Failure<RelocateOrchardResponse>(posUpdate.Error);
                    }

                    relocatedPositionCount++;
                    histories.Add(ChangeHistory.Create(
                        entityType: "PlantPosition",
                        entityId: pos.Id,
                        action: "Update",
                        changedFields: "Coordinates",
                        oldValues: JsonSerializer.Serialize(new { Coordinates = new { Longitude = oldCoord.X, Latitude = oldCoord.Y } }),
                        newValues: JsonSerializer.Serialize(new { Coordinates = new { Longitude = newPoint.X, Latitude = newPoint.Y } }),
                        reason: null,
                        changedBy: currentUser.Id,
                        actorType: ActorType.User,
                        changedAt: now));
                }
            }
        }

        if (histories.Count > 0)
        {
            await changeHistoryRepository.AddRangeAsync(histories, ct);
        }

        return Result.Success(new RelocateOrchardResponse(
            orchard.Id,
            newBoundaryJson,
            () => RowVersionHelper.ToBase64(orchard.RowVersion),
            zones.Count,
            relocatedRowCount,
            relocatedPositionCount,
            snapshotResult.Value.Id));
    }
}
