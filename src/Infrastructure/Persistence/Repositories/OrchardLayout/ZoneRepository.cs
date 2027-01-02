using System.Globalization;
using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.OrchardMap.Contracts;
#if !NAME_KEY_DROP
using HQSCare.Application.Features.Orchards;
#endif
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
#if !NAME_KEY_DROP
using HQSCare.Infrastructure.Persistence.Configurations;
#endif
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using HQSCare.Application.Features.OrchardMap.Common;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class ZoneRepository(ApplicationDbContext context)
#if NAME_KEY_DROP
    : IZoneRepository, IOrchardMapQueries
#else
    : IZoneRepository, IZoneLegacyCodes, IOrchardMapQueries
#endif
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

#if !NAME_KEY_DROP
    public Task<bool> ExistsByCodeAsync(Guid memberOrchardId, string normalizedCode, CancellationToken ct) =>
        context.Zones.AnyAsync(z => z.MemberOrchardId == memberOrchardId &&
            EF.Property<string>(z, LegacyCatalogCodeConfiguration.ZoneCode) == normalizedCode, ct);
#endif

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

        if (await context.OperationalExpenses.IgnoreQueryFilters().AnyAsync(x => x.RelatedZoneId == zoneId, ct))
        {
            return true;
        }

        if (await context.ChangeHistories.AnyAsync(x => x.EntityType == "Zone" && x.EntityId == zoneId, ct))
        {
            return true;
        }

        return false;
    }

#if NAME_KEY_DROP
    public Task AddAsync(Zone zone, CancellationToken ct) =>
        context.Zones.AddAsync(zone, ct).AsTask();
#else
    public async Task AddAsync(Zone zone, string code, bool codeWasSupplied, CancellationToken ct)
    {
        var entry = await context.Zones.AddAsync(zone, ct);
        entry.Property<string>(LegacyCatalogCodeConfiguration.ZoneCode).CurrentValue = code;
        if (codeWasSupplied)
        {
            context.CatalogInsertsWithExplicitCode.Add(zone);
        }
    }

    public string GetTrackedCode(Zone zone) =>
        context.Entry(zone).Property<string>(LegacyCatalogCodeConfiguration.ZoneCode).CurrentValue;
#endif

    public void Remove(Zone zone)
    {
        context.Zones.Remove(zone);
    }

    public void SetOriginalRowVersion(Zone zone, byte[] rowVersion)
    {
        context.Entry(zone).Property(z => z.RowVersion).OriginalValue = rowVersion;
    }

    // Read-side (IOrchardMapQueries)
    public async Task<OrchardMapHeaderResponse?> GetOrchardByOwnerIdAsync(Guid ownerId, CancellationToken ct = default)
    {
        var headers = await GetOwnedHeadersAsync(ownerId, null, ct);
        return headers.Count == 1 ? headers[0] : null;
    }

    public async Task<IReadOnlyList<OrchardMapHeaderResponse>> GetOwnedHeadersAsync(
        Guid ownerId, Guid? orchardId, CancellationToken ct = default)
    {
        var query = context.MemberOrchards.AsNoTracking().Where(o => o.OwnerId == ownerId);
        if (orchardId.HasValue)
        {
            query = query.Where(o => o.Id == orchardId.Value);
        }

        if (!orchardId.HasValue)
        {
            var legacyId = await LegacyOwnerOrchard.ResolveIdAsync(context, ownerId, ct);
            if (legacyId.HasValue)
            {
                query = query.Where(o => o.Id == legacyId.Value);
            }
        }

        // Keep ambiguity visible when historical evidence cannot identify a legacy orchard.
        var orchards = await query.OrderBy(o => o.Id).Take(2)
            .Select(o => new { o.Id, o.OrchardName, o.Status, o.Boundary })
            .ToListAsync(ct);
        return orchards.Select(o => new OrchardMapHeaderResponse(
            o.Id, o.OrchardName, o.Status,
            o.Boundary is null ? null : GeoJsonGeometryMapper.ToGeoJson(o.Boundary))).ToArray();
    }

    public async Task<OrchardMapLayersResponse> GetMapLayersAsync(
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

        return new OrchardMapLayersResponse(zones, rows, positions, truncated);
    }

    public async Task<MapSearchItemsResponse> SearchAsync(Guid orchardId, OrchardSearchCriteria criteria, CancellationToken ct = default)
    {
        // A criterion that does not describe an object type excludes that type, so the type is not queried at all.
        var hasPlantOnlyCriteria = criteria.VarietyId.HasValue || criteria.LifecycleStatuses.Count > 0
            || criteria.FruitTypeId.HasValue;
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

        return new MapSearchItemsResponse(zones, rows, positions, plants, truncated);
    }

    private async Task<(IReadOnlyList<MapSearchZoneResponse> Items, bool Truncated)> SearchZonesAsync(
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
            query = query.Where(z => EF.Functions.Collate(z.ZoneName, _accentInsensitiveCollation).Contains(term));
        }

        var rawZones = await query
            .OrderBy(z => z.ZoneName)
            .ThenBy(z => z.Id)
            .Take(_maxSearchResultsPerType + 1)
            .Select(z => new { z.Id, z.ZoneName, z.ZonePolygon })
            .ToListAsync(ct);

        var items = rawZones
            .Take(_maxSearchResultsPerType)
            .Select(z => new MapSearchZoneResponse(z.Id, z.ZoneName, GeoJsonGeometryMapper.ToGeoJson(z.ZonePolygon)))
            .ToList();

        return (items, rawZones.Count > _maxSearchResultsPerType);
    }

    private async Task<(IReadOnlyList<MapSearchRowResponse> Items, bool Truncated)> SearchRowsAsync(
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
            query = query.Where(r => EF.Functions.Collate(r.RowName, _accentInsensitiveCollation).Contains(term));
        }

        var rawRows = await query
            .OrderBy(r => r.Zone!.ZoneName)
            .ThenBy(r => r.Zone!.Id)
            .ThenBy(r => r.RowName)
            .ThenBy(r => r.Id)
            .Take(_maxSearchResultsPerType + 1)
            .Select(r => new
            {
                r.Id,
                r.ZoneId,
                ZoneName = r.Zone!.ZoneName,
                r.RowName,
                r.RowLineGeometry
            })
            .ToListAsync(ct);

        var items = rawRows
            .Take(_maxSearchResultsPerType)
            .Select(r => new MapSearchRowResponse(
                r.Id,
                r.ZoneId,
                r.ZoneName,
                r.RowName,
                GeoJsonGeometryMapper.ToGeoJson(r.RowLineGeometry)))
            .ToList();

        return (items, rawRows.Count > _maxSearchResultsPerType);
    }

    private async Task<(IReadOnlyList<MapSearchPositionResponse> Items, bool Truncated)> SearchPositionsAsync(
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
            .OrderBy(p => p.PlantingRow!.Zone!.ZoneName)
            .ThenBy(p => p.PlantingRow!.Zone!.Id)
            .ThenBy(p => p.PlantingRow!.RowName)
            .ThenBy(p => p.PlantingRowId)
            .ThenBy(p => p.PositionCode)
            .ThenBy(p => p.Id)
            .Take(_maxSearchResultsPerType + 1)
            .Select(p => new
            {
                p.Id,
                p.PlantingRow!.ZoneId,
                ZoneName = p.PlantingRow.Zone!.ZoneName,
                p.PlantingRowId,
                p.PlantingRow.RowName,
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
            .Select(p => new MapSearchPositionResponse(
                p.Id,
                p.ZoneId,
                p.ZoneName,
                p.PlantingRowId,
                p.RowName,
                p.PositionCode,
                GeoJsonGeometryMapper.ToGeoJson(p.Coordinates),
                p.CurrentPlant is null
                    ? null
                    : new MapPlantResponse(
                        p.CurrentPlant.Id,
                        p.CurrentPlant.VarietyId,
                        p.CurrentPlant.VarietyName,
                        p.CurrentPlant.LifecycleStatus,
                        p.CurrentPlant.PlantingDate)))
            .ToList();

        return (items, rawPositions.Count > _maxSearchResultsPerType);
    }

    private async Task<(IReadOnlyList<MapSearchPlantResponse> Items, bool Truncated)> SearchPlantsAsync(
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

        if (criteria.FruitTypeId is { } fruitTypeId)
        {
            query = query.Where(pl => pl.Variety!.FruitTypeId == fruitTypeId);
        }

        if (criteria.SearchTerm is { } term)
        {
            query = query.Where(pl => EF.Functions.Collate(pl.Variety!.Name, _accentInsensitiveCollation).Contains(term));
        }

        // Keep geometry outside the ordered TOP so only shortlisted plants need coordinates.
        var plantCandidates = query
            .Select(pl => new
            {
                pl.Id,
                ZoneId = pl.PlantPosition!.PlantingRow!.Zone!.Id,
                ZoneName = pl.PlantPosition.PlantingRow.Zone!.ZoneName,
                pl.PlantPosition.PlantingRowId,
                pl.PlantPosition.PlantingRow.RowName,
                pl.PlantPositionId,
                pl.PlantPosition.PositionCode,
                pl.VarietyId,
                VarietyName = pl.Variety!.Name,
                pl.LifecycleStatus,
                pl.PlantingDate,
                pl.StatusEffectiveDate,
                // Replacement history lists the active plant first, then the newest.
                ActiveSortKey = pl.LifecycleStatus == PlantLifecycleStatus.Active ? 0 : 1
            })
            .OrderBy(pl => pl.ZoneName)
            .ThenBy(pl => pl.ZoneId)
            .ThenBy(pl => pl.RowName)
            .ThenBy(pl => pl.PlantingRowId)
            .ThenBy(pl => pl.PositionCode)
            .ThenBy(pl => pl.ActiveSortKey)
            .ThenByDescending(pl => pl.PlantingDate)
            .ThenBy(pl => pl.Id)
            .Take(_maxSearchResultsPerType + 1);

        var rawPlants = await (
            from plant in plantCandidates
            join position in context.PlantPositions.AsNoTracking() on plant.PlantPositionId equals position.Id
            orderby plant.ZoneName, plant.ZoneId, plant.RowName, plant.PlantingRowId,
                plant.PositionCode, plant.ActiveSortKey, plant.PlantingDate descending, plant.Id
            select new { Plant = plant, position.Coordinates })
            .ToListAsync(ct);

        var items = rawPlants
            .Take(_maxSearchResultsPerType)
            .Select(result => new MapSearchPlantResponse(
                result.Plant.Id,
                result.Plant.ZoneId,
                result.Plant.ZoneName,
                result.Plant.PlantingRowId,
                result.Plant.RowName,
                result.Plant.PlantPositionId,
                result.Plant.PositionCode,
                result.Plant.VarietyId,
                result.Plant.VarietyName,
                result.Plant.LifecycleStatus,
                result.Plant.PlantingDate,
                result.Plant.StatusEffectiveDate,
                GeoJsonGeometryMapper.ToGeoJson(result.Coordinates)))
            .ToList();

        return (items, rawPlants.Count > _maxSearchResultsPerType);
    }

    private async Task<(IReadOnlyList<MapZoneResponse> Items, bool Truncated)> GetZonesAsync(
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
            .OrderBy(z => z.ZoneName)
            .ThenBy(z => z.Id)
            .Take(_maxZones + 1)
            .Select(z => new
            {
                z.Id,
                z.ZoneName,
                z.ZonePolygon
            })
            .ToListAsync(ct);

        if (rawZones.Count == 0)
        {
            return ([], false);
        }

        var isTruncated = rawZones.Count > _maxZones;
        var visibleZones = isTruncated ? rawZones.Take(_maxZones).ToList() : rawZones;
        var visibleZoneIds = visibleZones.Select(z => z.Id).ToHashSet();

        var careCounts = new Dictionary<Guid, int>();
        await AccumulateCountsAsync(
            DueCareTasks(orchardId, today)
                .Where(t => t.TargetScope == CareTaskTargetScope.Zone && t.TargetZoneId != null)
                .Select(t => t.TargetZoneId!.Value),
            visibleZoneIds,
            careCounts,
            ct);

        var findingCounts = new Dictionary<Guid, int>();
        await AccumulateCountsAsync(
            UnresolvedFindings(orchardId)
                .Where(f => f.AffectedScope == InspectionScope.Zone && f.AffectedZoneId != null)
                .Select(f => f.AffectedZoneId!.Value),
            visibleZoneIds,
            findingCounts,
            ct);

        var items = visibleZones
            .Select(z => new MapZoneResponse(
                z.Id,
                z.ZoneName,
                GeoJsonGeometryMapper.ToGeoJson(z.ZonePolygon),
                careCounts.GetValueOrDefault(z.Id),
                findingCounts.GetValueOrDefault(z.Id)))
            .ToList();

        return (items, isTruncated);
    }

    private async Task<(IReadOnlyList<MapRowResponse> Items, bool Truncated)> GetRowsAsync(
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
            .OrderBy(r => r.Zone!.ZoneName)
            .ThenBy(r => r.Zone!.Id)
            .ThenBy(r => r.RowName)
            .ThenBy(r => r.Id)
            .Take(_maxRows + 1)
            .Select(r => new
            {
                r.Id,
                r.ZoneId,
                r.RowName,
                r.RowLineGeometry
            })
            .ToListAsync(ct);

        if (rawRows.Count == 0)
        {
            return ([], false);
        }

        var isTruncated = rawRows.Count > _maxRows;
        var visibleRows = isTruncated ? rawRows.Take(_maxRows).ToList() : rawRows;
        var visibleRowIds = visibleRows.Select(r => r.Id).ToHashSet();

        var careCounts = new Dictionary<Guid, int>();
        await AccumulateCountsAsync(
            DueCareTasks(orchardId, today)
                .Where(t => t.TargetScope == CareTaskTargetScope.Row && t.TargetRowId != null)
                .Select(t => t.TargetRowId!.Value),
            visibleRowIds,
            careCounts,
            ct);

        var findingCounts = new Dictionary<Guid, int>();
        await AccumulateCountsAsync(
            UnresolvedFindings(orchardId)
                .Where(f => f.AffectedScope == InspectionScope.Row && f.AffectedRowId != null)
                .Select(f => f.AffectedRowId!.Value),
            visibleRowIds,
            findingCounts,
            ct);

        var items = visibleRows
            .Select(r => new MapRowResponse(
                r.Id,
                r.ZoneId,
                r.RowName,
                GeoJsonGeometryMapper.ToGeoJson(r.RowLineGeometry),
                careCounts.GetValueOrDefault(r.Id),
                findingCounts.GetValueOrDefault(r.Id)))
            .ToList();

        return (items, isTruncated);
    }

    private async Task<(IReadOnlyList<MapPositionResponse> Items, bool Truncated)> GetPositionsAsync(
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

        // Keep geometry out of the top-N sort. Only the selected keys need full position details.
        var positionKeys = query
            .Select(p => new
            {
                p.Id,
                p.PlantingRowId,
                p.PositionCode,
                ZoneName = p.PlantingRow!.Zone!.ZoneName,
                ZoneId = p.PlantingRow!.Zone!.Id,
                p.PlantingRow!.RowName
            })
            .OrderBy(p => p.ZoneName)
            .ThenBy(p => p.ZoneId)
            .ThenBy(p => p.RowName)
            .ThenBy(p => p.PlantingRowId)
            .ThenBy(p => p.PositionCode)
            .ThenBy(p => p.Id)
            .Take(_maxPositions + 1);

        // The filtered unique index allows at most one active plant per position.
        var activePlants = context.Plants
            .AsNoTracking()
            .Where(p => p.LifecycleStatus == PlantLifecycleStatus.Active);

        var rawPositions = await (
            from position in positionKeys
            join details in context.PlantPositions.AsNoTracking() on position.Id equals details.Id
            join activePlant in activePlants on position.Id equals activePlant.PlantPositionId into plants
            from plant in plants.DefaultIfEmpty()
            orderby position.ZoneName, position.ZoneId, position.RowName, position.PlantingRowId,
                position.PositionCode, position.Id
            select new
            {
                position.Id,
                position.PlantingRowId,
                position.PositionCode,
                details.Coordinates,
                PlantId = plant == null ? (Guid?)null : plant.Id,
                PlantVarietyId = plant == null ? (Guid?)null : plant.VarietyId,
                PlantVarietyName = plant == null || plant.Variety == null ? null : plant.Variety.Name,
                PlantStatus = plant == null ? (PlantLifecycleStatus?)null : plant.LifecycleStatus,
                PlantingDate = plant == null ? (DateOnly?)null : plant.PlantingDate
            })
            .ToListAsync(ct);

        if (rawPositions.Count == 0)
        {
            return ([], false);
        }

        var isTruncated = rawPositions.Count > _maxPositions;
        var visiblePositions = isTruncated ? rawPositions.Take(_maxPositions).ToList() : rawPositions;
        var activePlantIds = visiblePositions
            .Where(p => p.PlantId.HasValue)
            .Select(p => p.PlantId.GetValueOrDefault())
            .ToHashSet();

        var careCounts = new Dictionary<Guid, int>();
        var findingCounts = new Dictionary<Guid, int>();

        if (activePlantIds.Count > 0)
        {
            // Decouple indicator aggregation into flat orchard-scoped GROUP BY queries to avoid nested OR plans and >2,100 IN parameters.
            await AccumulateCountsAsync(
                DueCareTasks(orchardId, today)
                    .Where(t => t.TargetScope == CareTaskTargetScope.Plant && t.TargetPlantId != null)
                    .Select(t => t.TargetPlantId!.Value),
                activePlantIds,
                careCounts,
                ct);

            await AccumulateCountsAsync(
                context.CareTaskPlants
                    .AsNoTracking()
                    .Where(tp =>
                        tp.CareTask!.MemberOrchardId == orchardId &&
                        (tp.CareTask.Status == CareTaskStatus.Scheduled || tp.CareTask.Status == CareTaskStatus.InProgress) &&
                        tp.CareTask.ExecutionDate <= today &&
                        tp.CareTask.TargetScope == CareTaskTargetScope.SpecificPlants)
                    .Select(tp => tp.PlantId),
                activePlantIds,
                careCounts,
                ct);

            await AccumulateCountsAsync(
                UnresolvedFindings(orchardId)
                    .Where(f => f.AffectedScope == InspectionScope.Plant && f.AffectedPlantId != null)
                    .Select(f => f.AffectedPlantId!.Value),
                activePlantIds,
                findingCounts,
                ct);
        }

        var items = visiblePositions
            .Select(p =>
            {
                MapPlantResponse? currentPlant = null;
                var careAttentionCount = 0;
                var unresolvedFindingCount = 0;

                if (p is
                    {
                        PlantId: { } plantId,
                        PlantVarietyId: { } varietyId,
                        PlantVarietyName: { } varietyName,
                        PlantStatus: { } status,
                        PlantingDate: { } plantingDate
                    })
                {
                    currentPlant = new MapPlantResponse(plantId, varietyId, varietyName, status, plantingDate);
                    careAttentionCount = careCounts.GetValueOrDefault(plantId);
                    unresolvedFindingCount = findingCounts.GetValueOrDefault(plantId);
                }

                return new MapPositionResponse(
                    p.Id,
                    p.PlantingRowId,
                    p.PositionCode,
                    GeoJsonGeometryMapper.ToGeoJson(p.Coordinates),
                    currentPlant,
                    careAttentionCount,
                    unresolvedFindingCount);
            })
            .ToList();

        return (items, isTruncated);
    }

    private IQueryable<CareTask> DueCareTasks(Guid orchardId, DateOnly today) =>
        context.CareTasks
            .AsNoTracking()
            .Where(t =>
                t.MemberOrchardId == orchardId &&
                (t.Status == CareTaskStatus.Scheduled || t.Status == CareTaskStatus.InProgress) &&
                t.ExecutionDate <= today);

    private IQueryable<Finding> UnresolvedFindings(Guid orchardId) =>
        context.Findings
            .AsNoTracking()
            .Where(f =>
                f.MemberOrchardId == orchardId &&
                f.Status != FindingStatus.Resolved && f.Status != FindingStatus.Cancelled);

    private static async Task AccumulateCountsAsync(
        IQueryable<Guid> targetIds,
        HashSet<Guid> visibleIds,
        Dictionary<Guid, int> countsByTargetId,
        CancellationToken ct)
    {
        var grouped = await targetIds
            .GroupBy(id => id)
            .Select(g => new { TargetId = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        foreach (var row in grouped)
        {
            if (visibleIds.Contains(row.TargetId))
            {
                countsByTargetId[row.TargetId] = countsByTargetId.GetValueOrDefault(row.TargetId) + row.Count;
            }
        }
    }
}
