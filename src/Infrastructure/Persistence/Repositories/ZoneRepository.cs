using System.Globalization;
using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.OrchardMap.DTOs;
using HQSCare.Application.Features.Orchards;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class ZoneRepository(ApplicationDbContext context) : IZoneRepository, IZoneLegacyCodes, IOrchardMapQueries
{
    // Map layers are returned whole, so each layer has a fixed cap instead of paging per .rules/cqrs.md.
    private const int _maxZones = 500;
    private const int _maxRows = 2000;
    private const int _maxPositions = 5000;

    // Search results are a short list per object type that the owner narrows with more criteria (UC-042).
    private const int _maxSearchResultsPerType = 200;

    // The default collation differs between machines (dev Vietnamese_CI_AS, CI SQL_Latin1_General_CP1_CI_AS); forcing one keeps
    // name matching identical everywhere. Not Vietnamese_CI_AI: it treats u/ư, o/ơ, d/đ as different letters, so "buoi" misses "Bưởi".
    private const string _accentInsensitiveCollation = "Latin1_General_100_CI_AI";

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

    public Task<bool> ExistsByCodeAsync(Guid memberOrchardId, string normalizedCode, CancellationToken ct) =>
        context.Zones.AnyAsync(z => z.MemberOrchardId == memberOrchardId &&
            EF.Property<string>(z, LegacyCatalogCodeConfiguration.ZoneCode) == normalizedCode, ct);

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

    public async Task AddAsync(Zone zone, string code, CancellationToken ct)
    {
        var entry = await context.Zones.AddAsync(zone, ct);
        entry.Property<string>(LegacyCatalogCodeConfiguration.ZoneCode).CurrentValue = code;
    }

    public string GetTrackedCode(Zone zone) =>
        context.Entry(zone).Property<string>(LegacyCatalogCodeConfiguration.ZoneCode).CurrentValue;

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
            .Select(o => new
            {
                o.Id,
                OrchardCode = EF.Property<string>(o, LegacyCatalogCodeConfiguration.OrchardCode),
                o.OrchardName,
                o.Status,
                o.Boundary
            })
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

    public async Task<MapSearchItemsDto> SearchAsync(Guid orchardId, OrchardSearchCriteria criteria, CancellationToken ct = default)
    {
        // A criterion that does not describe an object type excludes that type, so the type is not queried at all.
        var hasPlantOnlyCriteria = criteria.VarietyId.HasValue || criteria.LifecycleStatuses.Count > 0
            || criteria.FruitType is not null || criteria.FruitTypeId.HasValue;
        var hasPositionOnlyCriteria = criteria.IsEmptyPosition.HasValue;
        int? positionCode = int.TryParse(criteria.SearchTerm, NumberStyles.None, CultureInfo.InvariantCulture, out var parsedCode)
            ? parsedCode
            : null;
        var truncated = new List<OrchardObjectType>();

        var (zones, zonesTruncated) =
            criteria.ObjectTypes.Contains(OrchardObjectType.Zone) && !criteria.RowId.HasValue && !hasPlantOnlyCriteria && !hasPositionOnlyCriteria
                ? await SearchZonesAsync(orchardId, criteria, ct)
                : ([], false);
        if (zonesTruncated)
        {
            truncated.Add(OrchardObjectType.Zone);
        }

        var (rows, rowsTruncated) = criteria.ObjectTypes.Contains(OrchardObjectType.Row) && !hasPlantOnlyCriteria && !hasPositionOnlyCriteria
            ? await SearchRowsAsync(orchardId, criteria, ct)
            : ([], false);
        if (rowsTruncated)
        {
            truncated.Add(OrchardObjectType.Row);
        }

        // Positions have no name, so a search term can only match their number.
        var (positions, positionsTruncated) =
            criteria.ObjectTypes.Contains(OrchardObjectType.Position) && !hasPlantOnlyCriteria &&
            (criteria.SearchTerm is null || positionCode.HasValue)
                ? await SearchPositionsAsync(orchardId, criteria, positionCode, ct)
                : ([], false);
        if (positionsTruncated)
        {
            truncated.Add(OrchardObjectType.Position);
        }

        var (plants, plantsTruncated) = criteria.ObjectTypes.Contains(OrchardObjectType.Plant) && !hasPositionOnlyCriteria
            ? await SearchPlantsAsync(orchardId, criteria, ct)
            : ([], false);
        if (plantsTruncated)
        {
            truncated.Add(OrchardObjectType.Plant);
        }

        return new MapSearchItemsDto(zones, rows, positions, plants, truncated);
    }

    private async Task<(IReadOnlyList<MapSearchZoneDto> Items, bool Truncated)> SearchZonesAsync(
        Guid orchardId,
        OrchardSearchCriteria criteria,
        CancellationToken ct)
    {
        var query = context.Zones
            .AsNoTracking()
            .Where(z => z.MemberOrchardId == orchardId);

        if (criteria.ZoneId is { } zoneId)
        {
            query = query.Where(z => z.Id == zoneId);
        }

        if (criteria.SearchTerm is { } term)
        {
            var upperTerm = term.ToUpperInvariant();
            query = query.Where(z =>
                EF.Property<string>(z, LegacyCatalogCodeConfiguration.ZoneCode).Contains(upperTerm) ||
                EF.Functions.Collate(z.ZoneName, _accentInsensitiveCollation).Contains(term));
        }

        var rawZones = await query
            .OrderBy(z => EF.Property<string>(z, LegacyCatalogCodeConfiguration.ZoneCode))
            .ThenBy(z => z.Id)
            .Take(_maxSearchResultsPerType + 1)
            .Select(z => new { z.Id, ZoneCode = EF.Property<string>(z, LegacyCatalogCodeConfiguration.ZoneCode), z.ZoneName, z.ZonePolygon })
            .ToListAsync(ct);

        var items = rawZones
            .Take(_maxSearchResultsPerType)
            .Select(z => new MapSearchZoneDto(z.Id, z.ZoneCode, z.ZoneName, GeoJsonGeometryMapper.ToGeoJson(z.ZonePolygon)))
            .ToList();

        return (items, rawZones.Count > _maxSearchResultsPerType);
    }

    private async Task<(IReadOnlyList<MapSearchRowDto> Items, bool Truncated)> SearchRowsAsync(
        Guid orchardId,
        OrchardSearchCriteria criteria,
        CancellationToken ct)
    {
        var query = context.PlantingRows
            .AsNoTracking()
            .Where(r => r.Zone!.MemberOrchardId == orchardId);

        if (criteria.ZoneId is { } zoneId)
        {
            query = query.Where(r => r.ZoneId == zoneId);
        }

        if (criteria.RowId is { } rowId)
        {
            query = query.Where(r => r.Id == rowId);
        }

        if (criteria.SearchTerm is { } term)
        {
            var upperTerm = term.ToUpperInvariant();
            query = query.Where(r =>
                EF.Property<string>(r, LegacyCatalogCodeConfiguration.RowCode).Contains(upperTerm) ||
                EF.Functions.Collate(r.RowName, _accentInsensitiveCollation).Contains(term));
        }

        var rawRows = await query
            .OrderBy(r => EF.Property<string>(r.Zone!, LegacyCatalogCodeConfiguration.ZoneCode))
            .ThenBy(r => EF.Property<string>(r, LegacyCatalogCodeConfiguration.RowCode))
            .ThenBy(r => r.Id)
            .Take(_maxSearchResultsPerType + 1)
            .Select(r => new
            {
                r.Id,
                r.ZoneId,
                ZoneCode = EF.Property<string>(r.Zone!, LegacyCatalogCodeConfiguration.ZoneCode),
                RowCode = EF.Property<string>(r, LegacyCatalogCodeConfiguration.RowCode),
                r.RowName,
                r.RowLineGeometry
            })
            .ToListAsync(ct);

        var items = rawRows
            .Take(_maxSearchResultsPerType)
            .Select(r => new MapSearchRowDto(
                r.Id,
                r.ZoneId,
                r.ZoneCode,
                r.RowCode,
                r.RowName,
                GeoJsonGeometryMapper.ToGeoJson(r.RowLineGeometry)))
            .ToList();

        return (items, rawRows.Count > _maxSearchResultsPerType);
    }

    private async Task<(IReadOnlyList<MapSearchPositionDto> Items, bool Truncated)> SearchPositionsAsync(
        Guid orchardId,
        OrchardSearchCriteria criteria,
        int? positionCode,
        CancellationToken ct)
    {
        var query = context.PlantPositions
            .AsNoTracking()
            .Where(p => p.PlantingRow!.Zone!.MemberOrchardId == orchardId);

        if (criteria.ZoneId is { } zoneId)
        {
            query = query.Where(p => p.PlantingRow!.ZoneId == zoneId);
        }

        if (criteria.RowId is { } rowId)
        {
            query = query.Where(p => p.PlantingRowId == rowId);
        }

        if (positionCode is { } code)
        {
            query = query.Where(p => p.PositionCode == code);
        }

        if (criteria.IsEmptyPosition is true)
        {
            query = query.Where(p => !p.Plants.Any(pl => pl.LifecycleStatus == PlantLifecycleStatus.Active));
        }
        else if (criteria.IsEmptyPosition is false)
        {
            query = query.Where(p => p.Plants.Any(pl => pl.LifecycleStatus == PlantLifecycleStatus.Active));
        }

        var rawPositions = await query
            .OrderBy(p => EF.Property<string>(p.PlantingRow!.Zone!, LegacyCatalogCodeConfiguration.ZoneCode))
            .ThenBy(p => EF.Property<string>(p.PlantingRow!, LegacyCatalogCodeConfiguration.RowCode))
            .ThenBy(p => p.PositionCode)
            .ThenBy(p => p.Id)
            .Take(_maxSearchResultsPerType + 1)
            .Select(p => new
            {
                p.Id,
                p.PlantingRow!.ZoneId,
                ZoneCode = EF.Property<string>(p.PlantingRow.Zone!, LegacyCatalogCodeConfiguration.ZoneCode),
                p.PlantingRowId,
                RowCode = EF.Property<string>(p.PlantingRow, LegacyCatalogCodeConfiguration.RowCode),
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
                    .FirstOrDefault()
            })
            .ToListAsync(ct);

        var items = rawPositions
            .Take(_maxSearchResultsPerType)
            .Select(p => new MapSearchPositionDto(
                p.Id,
                p.ZoneId,
                p.ZoneCode,
                p.PlantingRowId,
                p.RowCode,
                p.PositionCode,
                GeoJsonGeometryMapper.ToGeoJson(p.Coordinates),
                p.CurrentPlant is null
                    ? null
                    : new MapPlantDto(
                        p.CurrentPlant.Id,
                        p.CurrentPlant.VarietyId,
                        p.CurrentPlant.VarietyName,
                        p.CurrentPlant.LifecycleStatus,
                        p.CurrentPlant.PlantingDate)))
            .ToList();

        return (items, rawPositions.Count > _maxSearchResultsPerType);
    }

    private async Task<(IReadOnlyList<MapSearchPlantDto> Items, bool Truncated)> SearchPlantsAsync(
        Guid orchardId,
        OrchardSearchCriteria criteria,
        CancellationToken ct)
    {
        var query = context.Plants
            .AsNoTracking()
            .Where(pl => pl.PlantPosition!.PlantingRow!.Zone!.MemberOrchardId == orchardId);

        if (criteria.ZoneId is { } zoneId)
        {
            query = query.Where(pl => pl.PlantPosition!.PlantingRow!.ZoneId == zoneId);
        }

        if (criteria.RowId is { } rowId)
        {
            query = query.Where(pl => pl.PlantPosition!.PlantingRowId == rowId);
        }

        if (criteria.VarietyId is { } varietyId)
        {
            query = query.Where(pl => pl.VarietyId == varietyId);
        }

        if (criteria.LifecycleStatuses.Count > 0)
        {
            var statuses = criteria.LifecycleStatuses.ToArray();
            query = query.Where(pl => statuses.Contains(pl.LifecycleStatus));
        }

        if (criteria.FruitType is { } fruitType)
        {
            query = query.Where(pl => EF.Property<string>(pl.Variety!.FruitType!, LegacyCatalogCodeConfiguration.Code) == fruitType);
        }

        if (criteria.FruitTypeId is { } fruitTypeId)
        {
            query = query.Where(pl => pl.Variety!.FruitTypeId == fruitTypeId);
        }

        if (criteria.SearchTerm is { } term)
        {
            var upperTerm = term.ToUpperInvariant();
            query = query.Where(pl =>
                EF.Property<string>(pl.Variety!, LegacyCatalogCodeConfiguration.Code).Contains(upperTerm) ||
                EF.Functions.Collate(pl.Variety!.Name, _accentInsensitiveCollation).Contains(term));
        }

        // Plants of one position (replacement history) list the current plant first, then the newest.
        var rawPlants = await query
            .OrderBy(pl => EF.Property<string>(pl.PlantPosition!.PlantingRow!.Zone!, LegacyCatalogCodeConfiguration.ZoneCode))
            .ThenBy(pl => EF.Property<string>(pl.PlantPosition!.PlantingRow!, LegacyCatalogCodeConfiguration.RowCode))
            .ThenBy(pl => pl.PlantPosition!.PositionCode)
            .ThenBy(pl => pl.LifecycleStatus == PlantLifecycleStatus.Active ? 0 : 1)
            .ThenByDescending(pl => pl.PlantingDate)
            .ThenBy(pl => pl.Id)
            .Take(_maxSearchResultsPerType + 1)
            .Select(pl => new
            {
                pl.Id,
                pl.PlantPosition!.PlantingRow!.ZoneId,
                ZoneCode = EF.Property<string>(pl.PlantPosition.PlantingRow.Zone!, LegacyCatalogCodeConfiguration.ZoneCode),
                pl.PlantPosition.PlantingRowId,
                RowCode = EF.Property<string>(pl.PlantPosition.PlantingRow, LegacyCatalogCodeConfiguration.RowCode),
                pl.PlantPositionId,
                pl.PlantPosition.PositionCode,
                pl.VarietyId,
                VarietyCode = EF.Property<string>(pl.Variety!, LegacyCatalogCodeConfiguration.Code),
                VarietyName = pl.Variety!.Name,
                pl.LifecycleStatus,
                pl.PlantingDate,
                pl.StatusEffectiveDate,
                pl.PlantPosition.Coordinates
            })
            .ToListAsync(ct);

        var items = rawPlants
            .Take(_maxSearchResultsPerType)
            .Select(pl => new MapSearchPlantDto(
                pl.Id,
                pl.ZoneId,
                pl.ZoneCode,
                pl.PlantingRowId,
                pl.RowCode,
                pl.PlantPositionId,
                pl.PositionCode,
                pl.VarietyId,
                pl.VarietyCode,
                pl.VarietyName,
                pl.LifecycleStatus,
                pl.PlantingDate,
                pl.StatusEffectiveDate,
                GeoJsonGeometryMapper.ToGeoJson(pl.Coordinates)))
            .ToList();

        return (items, rawPlants.Count > _maxSearchResultsPerType);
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
            .OrderBy(z => EF.Property<string>(z, LegacyCatalogCodeConfiguration.ZoneCode))
            .ThenBy(z => z.Id)
            .Take(_maxZones + 1)
            .Select(z => new
            {
                z.Id,
                ZoneCode = EF.Property<string>(z, LegacyCatalogCodeConfiguration.ZoneCode),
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
            .OrderBy(r => EF.Property<string>(r.Zone!, LegacyCatalogCodeConfiguration.ZoneCode))
            .ThenBy(r => EF.Property<string>(r, LegacyCatalogCodeConfiguration.RowCode))
            .ThenBy(r => r.Id)
            .Take(_maxRows + 1)
            .Select(r => new
            {
                r.Id,
                r.ZoneId,
                RowCode = EF.Property<string>(r, LegacyCatalogCodeConfiguration.RowCode),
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
            .OrderBy(p => EF.Property<string>(p.PlantingRow!.Zone!, LegacyCatalogCodeConfiguration.ZoneCode))
            .ThenBy(p => EF.Property<string>(p.PlantingRow!, LegacyCatalogCodeConfiguration.RowCode))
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
