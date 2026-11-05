using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.OrchardMap.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class ZoneRepository(ApplicationDbContext context) : IZoneRepository, IOrchardMapQueries
{
    // Map layers are returned whole, so each layer has a fixed cap instead of paging per .rules/cqrs.md.
    private const int _maxZones = 500;
    private const int _maxRows = 2000;
    private const int _maxPositions = 5000;

    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);

    // Write-side (IZoneRepository)
    public async Task<Zone?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Zones
            .Include(z => z.PlantingRows)
            .FirstOrDefaultAsync(z => z.Id == id, ct);
    }

    public async Task<Zone?> GetByIdWithoutRowsAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Zones
            .FirstOrDefaultAsync(z => z.Id == id, ct);
    }

    public async Task<int?> GetVertexCountByIdAsync(Guid zoneId, Guid? memberOrchardId = null, CancellationToken ct = default)
    {
        var query = context.Zones.Where(z => z.Id == zoneId);
        if (memberOrchardId.HasValue)
        {
            query = query.Where(z => z.MemberOrchardId == memberOrchardId.Value);
        }

        return await query
            .Select(z => (int?)z.ZonePolygon.NumPoints)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<Zone>> GetByMemberOrchardIdAsync(Guid memberOrchardId, CancellationToken ct = default)
    {
        return await context.Zones
            .Where(z => z.MemberOrchardId == memberOrchardId)
            .ToListAsync(ct);
    }

    public async Task<bool> ExistsByCodeAsync(Guid memberOrchardId, string normalizedCode, CancellationToken ct = default)
    {
        return await context.Zones
            .AnyAsync(z => z.MemberOrchardId == memberOrchardId && z.ZoneCode == normalizedCode, ct);
    }

    public async Task<bool> HasAssociatedHistoryAsync(Guid zoneId, CancellationToken ct = default)
    {
        if (await context.CropSeasons.AnyAsync(x => x.ZoneId == zoneId, ct))
        {
            return true;
        }

        if (await context.CareTasks.AnyAsync(x => x.TargetZoneId == zoneId, ct))
        {
            return true;
        }

        if (await context.Findings.AnyAsync(x => x.AffectedZoneId == zoneId, ct))
        {
            return true;
        }

        if (await context.DeliveryLots.AnyAsync(x => x.ZoneId == zoneId, ct))
        {
            return true;
        }

        if (await context.InspectionResults.AnyAsync(x => x.TargetZoneId == zoneId, ct))
        {
            return true;
        }

        if (await context.RevenueTransactions.AnyAsync(x => x.ZoneId == zoneId, ct))
        {
            return true;
        }

        if (await context.HarvestRecords.AnyAsync(x => x.ZoneId == zoneId, ct))
        {
            return true;
        }

        if (await context.OperationalExpenses.AnyAsync(x => x.RelatedZoneId == zoneId, ct))
        {
            return true;
        }

        if (await context.ChangeHistories.AnyAsync(x => x.EntityType == "Zone" && x.EntityId == zoneId, ct))
        {
            return true;
        }

        return false;
    }

    public async Task AddAsync(Zone zone, CancellationToken ct = default)
    {
        await context.Zones.AddAsync(zone, ct);
    }

    public void Remove(Zone zone)
    {
        context.Zones.Remove(zone);
    }

    public void SetOriginalRowVersion(Zone zone, byte[] rowVersion)
    {
        context.Entry(zone).Property(z => z.RowVersion).OriginalValue = rowVersion;
    }

    // Read-side (IOrchardMapQueries)
    public async Task<OrchardMapHeaderDto?> GetOrchardByOwnerIdAsync(Guid ownerId, CancellationToken ct = default)
    {
        // OwnerId has a filtered unique index, so an owner has at most one orchard; filtering by the caller is the data-isolation boundary.
        var orchard = await context.MemberOrchards
            .AsNoTracking()
            .Where(o => o.OwnerId == ownerId)
            .Select(o => new { o.Id, o.OrchardCode, o.OrchardName, o.Status, o.Boundary })
            .FirstOrDefaultAsync(ct);

        if (orchard is null)
        {
            return null;
        }

        // Geometry is converted after materialization because SQL Server cannot produce GeoJSON.
        var boundary = orchard.Boundary is null ? null : GeoJsonGeometryMapper.ToGeoJson(orchard.Boundary);
        return new OrchardMapHeaderDto(orchard.Id, orchard.OrchardCode, orchard.OrchardName, orchard.Status, boundary);
    }

    public async Task<OrchardMapLayersDto> GetMapLayersAsync(
        Guid orchardId,
        IReadOnlyCollection<OrchardMapLayer> layers,
        MapBoundingBox? area,
        DateOnly today,
        CancellationToken ct = default)
    {
        var areaPolygon = area is null
            ? null
            : _geometryFactory.ToGeometry(new Envelope(area.MinLongitude, area.MaxLongitude, area.MinLatitude, area.MaxLatitude));
        if (areaPolygon is not null)
        {
            areaPolygon.SRID = 4326;
        }

        var truncated = new List<OrchardMapLayer>();

        var (zones, zonesTruncated) = layers.Contains(OrchardMapLayer.Zones)
            ? await GetZonesAsync(orchardId, areaPolygon, today, ct)
            : ([], false);
        if (zonesTruncated)
        {
            truncated.Add(OrchardMapLayer.Zones);
        }

        var (rows, rowsTruncated) = layers.Contains(OrchardMapLayer.Rows)
            ? await GetRowsAsync(orchardId, areaPolygon, today, ct)
            : ([], false);
        if (rowsTruncated)
        {
            truncated.Add(OrchardMapLayer.Rows);
        }

        var (positions, positionsTruncated) = layers.Contains(OrchardMapLayer.Positions)
            ? await GetPositionsAsync(orchardId, areaPolygon, today, ct)
            : ([], false);
        if (positionsTruncated)
        {
            truncated.Add(OrchardMapLayer.Positions);
        }

        return new OrchardMapLayersDto(zones, rows, positions, truncated);
    }

    private async Task<(IReadOnlyList<MapZoneDto> Items, bool Truncated)> GetZonesAsync(
        Guid orchardId,
        Geometry? areaPolygon,
        DateOnly today,
        CancellationToken ct)
    {
        var query = context.Zones
            .AsNoTracking()
            .Where(z => z.MemberOrchardId == orchardId);

        if (areaPolygon is not null)
        {
            query = query.Where(z => z.ZonePolygon.Intersects(areaPolygon));
        }

        var rawZones = await query
            .OrderBy(z => z.ZoneCode)
            .ThenBy(z => z.Id)
            .Take(_maxZones + 1)
            .Select(z => new
            {
                z.Id,
                z.ZoneCode,
                z.ZoneName,
                z.ZonePolygon,
                CareAttentionCount = context.CareTasks.Count(t =>
                    (t.Status == CareTaskStatus.Scheduled || t.Status == CareTaskStatus.InProgress) &&
                    t.ExecutionDate <= today &&
                    t.TargetScope == CareTaskTargetScope.Zone &&
                    t.TargetZoneId == z.Id),
                UnresolvedFindingCount = context.Findings.Count(f =>
                    f.Status != FindingStatus.Resolved &&
                    f.AffectedScope == InspectionScope.Zone &&
                    f.AffectedZoneId == z.Id)
            })
            .ToListAsync(ct);

        var isTruncated = rawZones.Count > _maxZones;
        var items = rawZones
            .Take(_maxZones)
            .Select(z => new MapZoneDto(
                z.Id,
                z.ZoneCode,
                z.ZoneName,
                GeoJsonGeometryMapper.ToGeoJson(z.ZonePolygon),
                z.CareAttentionCount,
                z.UnresolvedFindingCount))
            .ToList();

        return (items, isTruncated);
    }

    private async Task<(IReadOnlyList<MapRowDto> Items, bool Truncated)> GetRowsAsync(
        Guid orchardId,
        Geometry? areaPolygon,
        DateOnly today,
        CancellationToken ct)
    {
        var query = context.PlantingRows
            .AsNoTracking()
            .Where(r => r.Zone!.MemberOrchardId == orchardId);

        if (areaPolygon is not null)
        {
            query = query.Where(r => r.RowLineGeometry.Intersects(areaPolygon));
        }

        var rawRows = await query
            .OrderBy(r => r.Zone!.ZoneCode)
            .ThenBy(r => r.RowCode)
            .ThenBy(r => r.Id)
            .Take(_maxRows + 1)
            .Select(r => new
            {
                r.Id,
                r.ZoneId,
                r.RowCode,
                r.RowName,
                r.RowLineGeometry,
                CareAttentionCount = context.CareTasks.Count(t =>
                    (t.Status == CareTaskStatus.Scheduled || t.Status == CareTaskStatus.InProgress) &&
                    t.ExecutionDate <= today &&
                    t.TargetScope == CareTaskTargetScope.Row &&
                    t.TargetRowId == r.Id),
                UnresolvedFindingCount = context.Findings.Count(f =>
                    f.Status != FindingStatus.Resolved &&
                    f.AffectedScope == InspectionScope.Row &&
                    f.AffectedRowId == r.Id)
            })
            .ToListAsync(ct);

        var isTruncated = rawRows.Count > _maxRows;
        var items = rawRows
            .Take(_maxRows)
            .Select(r => new MapRowDto(
                r.Id,
                r.ZoneId,
                r.RowCode,
                r.RowName,
                GeoJsonGeometryMapper.ToGeoJson(r.RowLineGeometry),
                r.CareAttentionCount,
                r.UnresolvedFindingCount))
            .ToList();

        return (items, isTruncated);
    }

    private async Task<(IReadOnlyList<MapPositionDto> Items, bool Truncated)> GetPositionsAsync(
        Guid orchardId,
        Geometry? areaPolygon,
        DateOnly today,
        CancellationToken ct)
    {
        var query = context.PlantPositions
            .AsNoTracking()
            .Where(p => p.PlantingRow!.Zone!.MemberOrchardId == orchardId);

        if (areaPolygon is not null)
        {
            query = query.Where(p => p.Coordinates.Intersects(areaPolygon));
        }

        var rawPositions = await query
            .OrderBy(p => p.PlantingRow!.Zone!.ZoneCode)
            .ThenBy(p => p.PlantingRow!.RowCode)
            .ThenBy(p => p.PositionCode)
            .ThenBy(p => p.Id)
            .Take(_maxPositions + 1)
            .Select(p => new
            {
                p.Id,
                p.PlantingRowId,
                p.PositionCode,
                p.Coordinates,
                CurrentPlant = p.Plants
                    .Where(pl => pl.LifecycleStatus == PlantLifecycleStatus.Active)
                    .Select(pl => new
                    {
                        pl.Id,
                        pl.VarietyId,
                        VarietyName = pl.Variety!.Name,
                        pl.LifecycleStatus,
                        pl.PlantingDate
                    })
                    .FirstOrDefault(),
                CareAttentionCount = context.CareTasks.Count(t =>
                    (t.Status == CareTaskStatus.Scheduled || t.Status == CareTaskStatus.InProgress) &&
                    t.ExecutionDate <= today &&
                    p.Plants.Any(pl => pl.LifecycleStatus == PlantLifecycleStatus.Active &&
                        ((t.TargetScope == CareTaskTargetScope.Plant && t.TargetPlantId == pl.Id) ||
                         (t.TargetScope == CareTaskTargetScope.SpecificPlants && t.TargetPlants.Any(tp => tp.PlantId == pl.Id))))),
                UnresolvedFindingCount = context.Findings.Count(f =>
                    f.Status != FindingStatus.Resolved &&
                    f.AffectedScope == InspectionScope.Plant &&
                    p.Plants.Any(pl => pl.LifecycleStatus == PlantLifecycleStatus.Active && f.AffectedPlantId == pl.Id))
            })
            .ToListAsync(ct);

        var isTruncated = rawPositions.Count > _maxPositions;
        var items = rawPositions
            .Take(_maxPositions)
            .Select(p => new MapPositionDto(
                p.Id,
                p.PlantingRowId,
                p.PositionCode,
                GeoJsonGeometryMapper.ToGeoJson(p.Coordinates),
                p.CurrentPlant is null
                    ? null
                    : new MapPlantDto(
                        p.CurrentPlant.Id,
                        p.CurrentPlant.VarietyId,
                        p.CurrentPlant.VarietyName,
                        p.CurrentPlant.LifecycleStatus,
                        p.CurrentPlant.PlantingDate),
                p.CareAttentionCount,
                p.UnresolvedFindingCount))
            .ToList();

        return (items, isTruncated);
    }
}
