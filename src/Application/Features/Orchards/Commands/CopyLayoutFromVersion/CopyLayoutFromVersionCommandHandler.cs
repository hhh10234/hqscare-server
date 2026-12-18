using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using MediatR;
using NetTopologySuite.Geometries;
using HQSCare.Application.Features.Orchards.Validation;

namespace HQSCare.Application.Features.Orchards.Commands.CopyLayoutFromVersion;

internal sealed class CopyLayoutFromVersionCommandHandler(
    IMemberOrchardRepository memberOrchardRepository,
    IZoneRepository zoneRepository,
    IPlantingRowRepository plantingRowRepository,
#if !NAME_KEY_DROP
    IPlantingRowLegacyCodes legacyCodes,
#endif
    IPlantPositionRepository plantPositionRepository,
    IOrchardLayoutVersionRepository layoutVersionRepository,
    IChangeHistoryRepository changeHistoryRepository,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
    : IRequestHandler<CopyLayoutFromVersionCommand, Result<AutoGenerateZoneLayoutResponse>>
{
    public async Task<Result<AutoGenerateZoneLayoutResponse>> Handle(
        CopyLayoutFromVersionCommand request,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var orchard = await memberOrchardRepository.GetByIdAsync(request.OrchardId, ct);
        if (orchard is null || orchard.OwnerId != currentUser.Id)
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(MemberOrchardErrors.NotFound(request.OrchardId));
        }

        if (orchard.Status != OrchardStatus.Active)
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(MemberOrchardErrors.OrchardInactive);
        }

        var targetZone = await zoneRepository.GetByIdWithoutRowsAsync(request.ZoneId, ct);
        if (targetZone is null || targetZone.MemberOrchardId != orchard.Id)
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(ZoneErrors.NotFound(request.ZoneId));
        }

        if (!RowVersionHelper.TryParse(request.ZoneRowVersion, out var zoneRowVersionBytes))
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(
                Error.Validation(PlantingRowValidationCodes.ZoneRowVersionInvalidFormat, "Invalid zone row version format."));
        }

        if (!targetZone.RowVersion.SequenceEqual(zoneRowVersionBytes))
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(CommonErrors.ConcurrencyConflict);
        }

        zoneRepository.SetOriginalRowVersion(targetZone, zoneRowVersionBytes);

        var existingRows = await plantingRowRepository.GetByZoneIdAsync(targetZone.Id, ct);
        if (existingRows.Count > 0)
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(ZoneErrors.AlreadyHasPlantingRows);
        }

        var version = await layoutVersionRepository.GetByIdAsync(orchard.Id, request.VersionId, ct);
        if (version is null)
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(OrchardLayoutVersionErrors.NotFound(request.VersionId));
        }

        var payloadResult = OrchardLayoutSnapshotSerializer.Decompress(version.CompressedPayload);
        if (payloadResult.IsFailure)
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(payloadResult.Error);
        }

        var sourceZone = payloadResult.Value.Zones.FirstOrDefault(z => z.OriginalZoneId == request.SourceZoneId);
        if (sourceZone is null)
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(
                OrchardLayoutVersionErrors.SourceZoneNotFoundInVersion(request.SourceZoneId));
        }

        if (sourceZone.Rows.Count > ZoneAutoLayoutCalculator.MaxRowsBudget)
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(PlantPositionErrors.ResourceBudgetExceeded);
        }

        var totalPositionsCount = request.IncludePositions
            ? sourceZone.Rows.Sum(r => r.Positions.Count)
            : 0;

        if (totalPositionsCount > ZoneAutoLayoutCalculator.MaxPositionsBudget)
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(PlantPositionErrors.ResourceBudgetExceeded);
        }

        if (sourceZone.Rows.Count == 0)
        {
            return Result.Success(new AutoGenerateZoneLayoutResponse(
                targetZone.Id,
                () => RowVersionHelper.ToBase64(targetZone.RowVersion),
                0,
                0,
                []));
        }

        if (!GeoJsonPolygonParser.TryParse(sourceZone.ZonePolygon, out var sourcePolygon))
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(ZoneErrors.VersionLayoutIncompatibleWithCurrentPolygon);
        }

        var sourceCentroid = sourcePolygon.Centroid;
        var targetCentroid = targetZone.ZonePolygon.Centroid;
        var affineResult = OrchardSpatialTransformHelper.CreateAffineTranslation(
            sourceCentroid.X,
            sourceCentroid.Y,
            targetCentroid.X,
            targetCentroid.Y);

        if (affineResult.IsFailure)
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(ZoneErrors.VersionLayoutIncompatibleWithCurrentPolygon);
        }

        var affine = affineResult.Value;
        var rowSpecs = new List<ZoneRowPersistSpec>(sourceZone.Rows.Count);

        foreach (var sourceRow in sourceZone.Rows)
        {
            ct.ThrowIfCancellationRequested();

            if (!GeoJsonLineStringParser.TryParse(sourceRow.RowLineGeometry, out var sourceLine))
            {
                return Result.Failure<AutoGenerateZoneLayoutResponse>(ZoneErrors.VersionLayoutIncompatibleWithCurrentPolygon);
            }

            var rowTransformResult = OrchardSpatialTransformHelper.TransformLineStringAndSnap(
                sourceLine,
                affine,
                targetZone.ZonePolygon,
                ZoneErrors.VersionLayoutIncompatibleWithCurrentPolygon);

            if (rowTransformResult.IsFailure)
            {
                return Result.Failure<AutoGenerateZoneLayoutResponse>(ZoneErrors.VersionLayoutIncompatibleWithCurrentPolygon);
            }

            var posSpecs = new List<(int PositionCode, Point Coordinates)>();
            if (request.IncludePositions)
            {
                foreach (var sourcePos in sourceRow.Positions.OrderBy(p => p.PositionCode))
                {
                    var rawPoint = OrchardSpatialTransformHelper.Wgs84Factory.CreatePoint(
                        new Coordinate(sourcePos.Coordinates.Longitude, sourcePos.Coordinates.Latitude));

                    var posTransformResult = OrchardSpatialTransformHelper.TransformPointAndSnap(
                        rawPoint,
                        affine,
                        targetZone.ZonePolygon,
                        ZoneErrors.VersionLayoutIncompatibleWithCurrentPolygon);

                    if (posTransformResult.IsFailure)
                    {
                        return Result.Failure<AutoGenerateZoneLayoutResponse>(
                            ZoneErrors.VersionLayoutIncompatibleWithCurrentPolygon);
                    }

                    posSpecs.Add((sourcePos.PositionCode, posTransformResult.Value));
                }
            }

            rowSpecs.Add(new ZoneRowPersistSpec(sourceRow.RowName, rowTransformResult.Value, posSpecs));
        }

        var persistResult = await ZoneRowLayoutPersistenceHelper.PersistRowsAndPositionsAsync(
            targetZone,
            rowSpecs,
#if !NAME_KEY_DROP
            legacyCodes,
#endif
            plantingRowRepository,
            plantPositionRepository,
            changeHistoryRepository,
            currentUser.Id,
            timeProvider.GetUtcNow(),
            ct);

        if (persistResult.IsFailure)
        {
            return Result.Failure<AutoGenerateZoneLayoutResponse>(persistResult.Error);
        }

        var (createdRows, persistedPositionCount) = persistResult.Value;
        return Result.Success(new AutoGenerateZoneLayoutResponse(
            targetZone.Id,
            () => RowVersionHelper.ToBase64(targetZone.RowVersion),
            createdRows.Count,
            persistedPositionCount,
            createdRows));
    }
}
