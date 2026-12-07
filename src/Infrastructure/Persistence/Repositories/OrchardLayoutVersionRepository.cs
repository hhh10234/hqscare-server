using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class OrchardLayoutVersionRepository(ApplicationDbContext context)
    : IOrchardLayoutVersionRepository, IOrchardLayoutVersionQueries, IOrchardLayoutSnapshotService
{
    private const int MaxSnapshotZones = 500;
    private const int MaxSnapshotRows = 5000;
    private const int MaxSnapshotPositions = 25_000;

    public Task<OrchardLayoutVersion?> GetByIdAsync(Guid orchardId, Guid versionId, CancellationToken ct = default) =>
        context.OrchardLayoutVersions
            .FirstOrDefaultAsync(v => v.Id == versionId && v.MemberOrchardId == orchardId, ct);

    public async Task<int> GetNextVersionNumberAsync(Guid orchardId, CancellationToken ct = default)
    {
        var dbMax = await context.OrchardLayoutVersions
            .AsNoTracking()
            .Where(v => v.MemberOrchardId == orchardId)
            .MaxAsync(v => (int?)v.VersionNumber, ct) ?? 0;

        var pendingMax = context.ChangeTracker.Entries<OrchardLayoutVersion>()
            .Where(e => e.State == EntityState.Added && e.Entity.MemberOrchardId == orchardId)
            .Select(e => (int?)e.Entity.VersionNumber)
            .Max() ?? 0;

        return Math.Max(dbMax, pendingMax) + 1;
    }

    public Task<int> CountManualVersionsAsync(Guid orchardId, CancellationToken ct = default) =>
        context.OrchardLayoutVersions
            .AsNoTracking()
            .CountAsync(
                v => v.MemberOrchardId == orchardId
                    && v.SourceType == OrchardLayoutVersion.SourceTypeManual,
                ct);

    public Task AddAsync(OrchardLayoutVersion version, CancellationToken ct = default) =>
        context.OrchardLayoutVersions.AddAsync(version, ct).AsTask();

    public void Remove(OrchardLayoutVersion version) =>
        context.OrchardLayoutVersions.Remove(version);

    public async Task<PaginatedList<OrchardLayoutVersionSummaryDto>> GetPagedAsync(
        Guid orchardId,
        int pageNumber,
        int pageSize,
        Guid? cropSeasonId,
        string? sourceType,
        CancellationToken ct = default)
    {
        var query = context.OrchardLayoutVersions
            .AsNoTracking()
            .Where(v => v.MemberOrchardId == orchardId);

        if (cropSeasonId.HasValue)
        {
            query = query.Where(v => v.CropSeasonId == cropSeasonId.Value);
        }

        if (!string.IsNullOrWhiteSpace(sourceType))
        {
            var trimmedSourceType = sourceType.Trim();
            query = query.Where(v => v.SourceType == trimmedSourceType);
        }

        var totalCount = await query.CountAsync(ct);

        // Select ONLY lightweight metadata columns; never materialize CompressedPayload in list reads.
        var items = await query
            .OrderByDescending(v => v.VersionNumber)
            .ThenByDescending(v => v.CapturedAt)
            .ThenBy(v => v.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(v => new OrchardLayoutVersionSummaryDto(
                v.Id,
                v.MemberOrchardId,
                v.VersionNumber,
                v.VersionName,
                v.Notes,
                v.SourceType,
                v.CropSeasonId,
                v.CropSeasonName,
                v.CapturedAt,
                v.ZoneCount,
                v.RowCount,
                v.PositionCount,
                v.ActivePlantCount))
            .ToListAsync(ct);

        return new PaginatedList<OrchardLayoutVersionSummaryDto>(items, totalCount, pageNumber, pageSize);
    }

    public async Task<Result<OrchardLayoutVersionDetailDto>> GetDetailByIdAsync(
        Guid orchardId,
        Guid versionId,
        CancellationToken ct = default)
    {
        var row = await context.OrchardLayoutVersions
            .AsNoTracking()
            .Where(v => v.Id == versionId && v.MemberOrchardId == orchardId)
            .Select(v => new
            {
                v.Id,
                v.MemberOrchardId,
                v.VersionNumber,
                v.VersionName,
                v.Notes,
                v.SourceType,
                v.CropSeasonId,
                v.CropSeasonName,
                v.CapturedAt,
                v.ZoneCount,
                v.RowCount,
                v.PositionCount,
                v.ActivePlantCount,
                v.CompressedPayload
            })
            .FirstOrDefaultAsync(ct);

        if (row is null)
        {
            return Result.Failure<OrchardLayoutVersionDetailDto>(OrchardLayoutVersionErrors.NotFound(versionId));
        }

        var payloadResult = OrchardLayoutSnapshotSerializer.Decompress(row.CompressedPayload);
        if (payloadResult.IsFailure)
        {
            return Result.Failure<OrchardLayoutVersionDetailDto>(payloadResult.Error);
        }

        var payload = payloadResult.Value;
        return Result.Success(new OrchardLayoutVersionDetailDto(
            row.Id,
            row.MemberOrchardId,
            row.VersionNumber,
            row.VersionName,
            row.Notes,
            row.SourceType,
            row.CropSeasonId,
            row.CropSeasonName,
            row.CapturedAt,
            row.ZoneCount,
            row.RowCount,
            row.PositionCount,
            row.ActivePlantCount,
            payload.Boundary,
            payload.BoundaryAreaSquareMeters,
            payload.Zones));
    }

    public async Task<Result<OrchardLayoutVersion>> CaptureAndStageSnapshotAsync(
        Guid orchardId,
        string versionName,
        string? notes,
        string sourceType,
        Guid? cropSeasonId,
        string? cropSeasonName,
        Guid? capturedByUserId,
        DateTimeOffset capturedAt,
        CancellationToken ct = default)
    {
        var orchard = await context.MemberOrchards
            .AsNoTracking()
            .Where(o => o.Id == orchardId)
            .Select(o => new { o.Id, o.Boundary })
            .FirstOrDefaultAsync(ct);

        if (orchard is null)
        {
            return Result.Failure<OrchardLayoutVersion>(MemberOrchardErrors.NotFound(orchardId));
        }

        var zoneCount = await context.Zones
            .AsNoTracking()
            .CountAsync(z => z.MemberOrchardId == orchardId, ct);
        if (zoneCount > MaxSnapshotZones)
        {
            return Result.Failure<OrchardLayoutVersion>(ZoneErrors.MapReadLimitExceeded);
        }

        var rowCount = await context.PlantingRows
            .AsNoTracking()
            .CountAsync(r => r.Zone!.MemberOrchardId == orchardId, ct);
        if (rowCount > MaxSnapshotRows)
        {
            return Result.Failure<OrchardLayoutVersion>(ZoneErrors.MapReadLimitExceeded);
        }

        var positionCount = await context.PlantPositions
            .AsNoTracking()
            .CountAsync(p => p.PlantingRow!.Zone!.MemberOrchardId == orchardId, ct);
        if (positionCount > MaxSnapshotPositions)
        {
            return Result.Failure<OrchardLayoutVersion>(ZoneErrors.MapReadLimitExceeded);
        }

        var zones = await context.Zones
            .AsNoTracking()
            .Where(z => z.MemberOrchardId == orchardId)
            .OrderBy(z => z.ZoneName)
            .ThenBy(z => z.Id)
            .Select(z => new { z.Id, z.ZoneName, z.ZonePolygon })
            .ToListAsync(ct);

        var rows = await context.PlantingRows
            .AsNoTracking()
            .Where(r => r.Zone!.MemberOrchardId == orchardId)
            .OrderBy(r => r.RowName)
            .ThenBy(r => r.Id)
            .Select(r => new { r.Id, r.ZoneId, r.RowName, r.RowLineGeometry })
            .ToListAsync(ct);

        var positions = await context.PlantPositions
            .AsNoTracking()
            .Where(p => p.PlantingRow!.Zone!.MemberOrchardId == orchardId)
            .OrderBy(p => p.PositionCode)
            .ThenBy(p => p.Id)
            .Select(p => new { p.Id, p.PlantingRowId, p.PositionCode, p.Coordinates })
            .ToListAsync(ct);

        var plants = await context.Plants
            .AsNoTracking()
            .Where(pl => context.PlantPositions
                .Where(pp => pp.PlantingRow!.Zone!.MemberOrchardId == orchardId)
                .Select(pp => pp.Id)
                .Contains(pl.PlantPositionId))
            .Select(pl => new
            {
                pl.Id,
                pl.PlantPositionId,
                pl.VarietyId,
                VarietyName = pl.Variety!.Name,
                pl.PlantingDate,
                pl.LifecycleStatus,
                pl.StatusEffectiveDate,
                pl.StatusReason,
                pl.Notes
            })
            .ToListAsync(ct);

        var seasons = await context.CropSeasons
            .AsNoTracking()
            .Where(cs => cs.Zone!.MemberOrchardId == orchardId)
            .OrderByDescending(cs => cs.StartDate)
            .ThenBy(cs => cs.Id)
            .Select(cs => new
            {
                cs.Id,
                cs.ZoneId,
                cs.SeasonName,
                cs.VarietyId,
                VarietyName = cs.Variety!.Name,
                cs.Status,
                cs.StartDate,
                cs.EndDate
            })
            .ToListAsync(ct);

        var careTaskCounts = await context.CareTasks
            .AsNoTracking()
            .Where(t => t.MemberOrchardId == orchardId && t.CropSeasonId != null)
            .GroupBy(t => t.CropSeasonId!.Value)
            .Select(g => new { SeasonId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.SeasonId, x => x.Count, ct);

        var findingRows = await context.Findings
            .AsNoTracking()
            .Where(f => f.MemberOrchardId == orchardId)
            .Select(f => new
            {
                f.RecordedDate,
                ZoneId = f.AffectedZoneId
                    ?? (f.AffectedRow != null ? (Guid?)f.AffectedRow.ZoneId : null)
                    ?? (f.AffectedPlant != null ? (Guid?)f.AffectedPlant.PlantPosition!.PlantingRow!.ZoneId : null)
            })
            .ToListAsync(ct);

        var inspectionRows = await context.InspectionResults
            .AsNoTracking()
            .Where(i => i.MemberOrchardId == orchardId)
            .Select(i => new
            {
                i.InspectionDate,
                ZoneId = i.TargetZoneId
                    ?? (i.TargetRow != null ? (Guid?)i.TargetRow.ZoneId : null)
                    ?? (i.TargetPlant != null ? (Guid?)i.TargetPlant.PlantPosition!.PlantingRow!.ZoneId : null)
            })
            .ToListAsync(ct);

        var harvestCounts = await context.HarvestRecords
            .AsNoTracking()
            .Where(h => h.CropSeason!.Zone!.MemberOrchardId == orchardId)
            .GroupBy(h => h.CropSeasonId)
            .Select(g => new { SeasonId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.SeasonId, x => x.Count, ct);

        var plantsByPosition = plants.ToLookup(p => p.PlantPositionId);
        var positionsByRow = positions.ToLookup(p => p.PlantingRowId);
        var rowsByZone = rows.ToLookup(r => r.ZoneId);
        var seasonsByZone = seasons.ToLookup(s => s.ZoneId);

        var totalActivePlantCount = 0;
        var zoneDtos = new List<VersionedZoneDetailDto>(zones.Count);

        foreach (var zone in zones)
        {
            ct.ThrowIfCancellationRequested();

            var zoneActivePlants = 0;
            var zonePositionCount = 0;
            var zoneRows = rowsByZone[zone.Id];
            var rowDtos = new List<VersionedRowDetailDto>();

            foreach (var row in zoneRows)
            {
                var rowActivePlants = 0;
                var rowPositions = positionsByRow[row.Id];
                var posDtos = new List<VersionedPositionDetailDto>();

                foreach (var pos in rowPositions)
                {
                    var posPlants = plantsByPosition[pos.Id].ToList();
                    var activePlant = posPlants.FirstOrDefault(p => p.LifecycleStatus == PlantLifecycleStatus.Active);
                    var historicalCount = posPlants.Count(p => p.LifecycleStatus != PlantLifecycleStatus.Active);

                    if (activePlant is not null)
                    {
                        rowActivePlants++;
                    }

                    var plantSnapshot = activePlant is null
                        ? null
                        : new VersionedPlantSnapshotDto(
                            activePlant.Id,
                            activePlant.VarietyId,
                            activePlant.VarietyName,
                            activePlant.PlantingDate,
                            activePlant.LifecycleStatus.ToString(),
                            activePlant.StatusEffectiveDate,
                            activePlant.StatusReason,
                            activePlant.Notes);

                    posDtos.Add(new VersionedPositionDetailDto(
                        pos.Id,
                        pos.PositionCode,
                        new PositionCoordinatesDto(pos.Coordinates.X, pos.Coordinates.Y),
                        plantSnapshot,
                        historicalCount));
                }

                rowDtos.Add(new VersionedRowDetailDto(
                    row.Id,
                    row.RowName,
                    GeoJsonLineStringParser.FromLineString(row.RowLineGeometry)!,
                    Math.Round(OrchardSpatialTransformHelper.ComputeApproximateLengthMeters(row.RowLineGeometry), 3),
                    posDtos.Count,
                    rowActivePlants,
                    posDtos));

                zoneActivePlants += rowActivePlants;
                zonePositionCount += posDtos.Count;
            }

            var seasonSummaries = seasonsByZone[zone.Id]
                .Select(s => new VersionedSeasonSummaryDto(
                    s.Id,
                    s.SeasonName,
                    s.VarietyId,
                    s.VarietyName,
                    s.Status.ToString(),
                    s.StartDate,
                    s.EndDate,
                    careTaskCounts.GetValueOrDefault(s.Id),
                    findingRows.Count(f => f.ZoneId == zone.Id && f.RecordedDate >= s.StartDate && (!s.EndDate.HasValue || f.RecordedDate <= s.EndDate.Value)),
                    inspectionRows.Count(i => i.ZoneId == zone.Id && i.InspectionDate >= s.StartDate && (!s.EndDate.HasValue || i.InspectionDate <= s.EndDate.Value)),
                    harvestCounts.GetValueOrDefault(s.Id)))
                .ToList();

            var zoneArea = Math.Round(
                OrchardSpatialTransformHelper.ComputeApproximateAreaSquareMeters(zone.ZonePolygon),
                3);

            zoneDtos.Add(new VersionedZoneDetailDto(
                zone.Id,
                zone.ZoneName,
                GeoJsonPolygonParser.FromPolygon(zone.ZonePolygon)!,
                zoneArea,
                rowDtos.Count,
                zonePositionCount,
                zoneActivePlants,
                seasonSummaries,
                rowDtos));

            totalActivePlantCount += zoneActivePlants;
        }

        double? boundaryArea = orchard.Boundary is null
            ? null
            : Math.Round(OrchardSpatialTransformHelper.ComputeApproximateAreaSquareMeters(orchard.Boundary), 3);

        var payload = new OrchardLayoutSnapshotPayload(
            GeoJsonPolygonParser.FromPolygon(orchard.Boundary),
            boundaryArea,
            zoneDtos);

        var compressedPayload = OrchardLayoutSnapshotSerializer.Compress(payload);
        var nextVersionNumber = await GetNextVersionNumberAsync(orchardId, ct);

        var version = OrchardLayoutVersion.Create(
            orchardId,
            nextVersionNumber,
            versionName,
            notes,
            sourceType,
            cropSeasonId,
            cropSeasonName,
            capturedAt,
            capturedByUserId,
            zoneDtos.Count,
            rowCount,
            positionCount,
            totalActivePlantCount,
            boundaryArea,
            compressedPayload);

        await context.OrchardLayoutVersions.AddAsync(version, ct);
        return Result.Success(version);
    }
}
