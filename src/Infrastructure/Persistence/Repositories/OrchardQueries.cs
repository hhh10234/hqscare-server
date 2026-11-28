using System.Data;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Application.Features.Orchards.Queries.GetOrchardSpatialSummary;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence.Configurations;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class OrchardQueries(ApplicationDbContext context) : IOrchardQueries
{
    private const int _maxZoneBreakdownCount = 50;
    private const int _maxVarietyBreakdownCount = 50;
    private const int _maxFruitTypeBreakdownCount = 20;
    private const int _maxRowBreakdownCount = 200;

    public async Task<BoundaryDto?> GetBoundaryAsync(Guid orchardId, Guid ownerId, CancellationToken ct = default)
    {
        var orchard = await context.MemberOrchards
            .AsNoTracking()
            .Where(o => o.Id == orchardId && o.OwnerId == ownerId)
            .Select(o => new
            {
                o.Id,
                o.Boundary,
                o.RowVersion
            })
            .FirstOrDefaultAsync(ct);

        if (orchard is null)
        {
            return null;
        }

        return new BoundaryDto
        {
            OrchardId = orchard.Id,
            Boundary = GeoJsonPolygonParser.FromPolygon(orchard.Boundary),
            RowVersion = RowVersionHelper.ToBase64(orchard.RowVersion)
        };
    }

    public async Task<ZoneDto?> GetZoneByIdAsync(Guid orchardId, Guid zoneId, Guid ownerId, CancellationToken ct = default)
    {
        var zone = await context.Zones
            .AsNoTracking()
            .Where(z => z.Id == zoneId && z.MemberOrchardId == orchardId && z.MemberOrchard!.OwnerId == ownerId)
            .Select(z => new
            {
                z.Id,
                z.MemberOrchardId,
                ZoneCode = EF.Property<string>(z, LegacyCatalogCodeConfiguration.ZoneCode),
                z.ZoneName,
                z.ZonePolygon,
                z.RowVersion
            })
            .FirstOrDefaultAsync(ct);

        if (zone is null)
        {
            return null;
        }

        return new ZoneDto
        {
            Id = zone.Id,
            OrchardId = zone.MemberOrchardId,
            ZoneCode = zone.ZoneCode,
            ZoneName = zone.ZoneName,
            ZonePolygon = GeoJsonPolygonParser.FromPolygon(zone.ZonePolygon)!,
            RowVersion = RowVersionHelper.ToBase64(zone.RowVersion)
        };
    }

    public async Task<PaginatedList<ZoneDto>> GetZonesPagedAsync(
        Guid orchardId,
        Guid ownerId,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
    {
        var query = context.Zones
            .AsNoTracking()
            .Where(z => z.MemberOrchardId == orchardId && z.MemberOrchard!.OwnerId == ownerId);

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderBy(z => EF.Property<string>(z, LegacyCatalogCodeConfiguration.ZoneCode))
            .ThenBy(z => z.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(z => new
            {
                z.Id,
                z.MemberOrchardId,
                ZoneCode = EF.Property<string>(z, LegacyCatalogCodeConfiguration.ZoneCode),
                z.ZoneName,
                z.ZonePolygon,
                z.RowVersion
            })
            .ToListAsync(ct);

        var dtos = items.Select(z => new ZoneDto
        {
            Id = z.Id,
            OrchardId = z.MemberOrchardId,
            ZoneCode = z.ZoneCode,
            ZoneName = z.ZoneName,
            ZonePolygon = GeoJsonPolygonParser.FromPolygon(z.ZonePolygon)!,
            RowVersion = RowVersionHelper.ToBase64(z.RowVersion)
        }).ToList();

        return new PaginatedList<ZoneDto>(dtos, totalCount, pageNumber, pageSize);
    }

    public async Task<PaginatedList<ZoneNameOptionDto>> GetZoneNameOptionsAsync(
        Guid orchardId, Guid ownerId, string? searchTerm, int pageNumber, int pageSize, CancellationToken ct = default)
    {
        var query = context.Zones
            .AsNoTracking()
            .Where(z => z.MemberOrchardId == orchardId && z.MemberOrchard!.OwnerId == ownerId);
        if (searchTerm is not null)
        {
            query = query.Where(z => z.ZoneName.Contains(searchTerm));
        }

        var totalCount = await query.CountAsync(ct);
        var rows = await query.OrderBy(z => z.ZoneName).ThenBy(z => z.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(z => new { z.Id, z.MemberOrchardId, z.ZoneName, z.ZonePolygon, z.RowVersion })
            .ToListAsync(ct);
        var items = rows.Select(z => new ZoneNameOptionDto(
            z.Id, z.MemberOrchardId, z.ZoneName, GeoJsonPolygonParser.FromPolygon(z.ZonePolygon)!,
            RowVersionHelper.ToBase64(z.RowVersion))).ToList();
        return new PaginatedList<ZoneNameOptionDto>(items, totalCount, pageNumber, pageSize);
    }

    public async Task<Result<ZoneMapListDto>> GetAllZonesAsync(
        Guid orchardId,
        Guid ownerId,
        CancellationToken ct = default)
    {
        var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        try
        {
            var belongsToOwner = await context.MemberOrchards
                .AsNoTracking()
                .AnyAsync(o => o.Id == orchardId && o.OwnerId == ownerId, ct);

            if (!belongsToOwner)
            {
                return Result.Failure<ZoneMapListDto>(MemberOrchardErrors.NotFound(orchardId));
            }

            var aggregate = await context.Zones
                .AsNoTracking()
                .Where(z => z.MemberOrchardId == orchardId)
                .GroupBy(_ => 1)
                .Select(g => new
                {
                    ZoneCount = g.LongCount(),
                    TotalPoints = g.Sum(z => (long)z.ZonePolygon.NumPoints)
                })
                .FirstOrDefaultAsync(ct);

            var zoneCount = aggregate?.ZoneCount ?? 0L;
            var totalPoints = aggregate?.TotalPoints ?? 0L;

            if (zoneCount > ZoneMapReadPolicy.MaxZonesPerOrchardMapRead ||
                totalPoints > ZoneMapReadPolicy.MaxTotalPolygonPointsPerOrchardMapRead)
            {
                return Result.Failure<ZoneMapListDto>(ZoneErrors.MapReadLimitExceeded);
            }

            if (zoneCount == 0L)
            {
                await transaction.CommitAsync(ct);
                return Result.Success(new ZoneMapListDto([]));
            }

            var rows = await context.Zones
                .AsNoTracking()
                .Where(z => z.MemberOrchardId == orchardId)
                .OrderBy(z => EF.Property<string>(z, LegacyCatalogCodeConfiguration.ZoneCode))
                .ThenBy(z => z.Id)
                .Select(z => new
                {
                    z.Id,
                    z.MemberOrchardId,
                    ZoneCode = EF.Property<string>(z, LegacyCatalogCodeConfiguration.ZoneCode),
                    z.ZoneName,
                    z.ZonePolygon,
                    z.RowVersion
                })
                .ToListAsync(ct);

            await transaction.CommitAsync(ct);
            await transaction.DisposeAsync();
            transaction = null;

            var items = new List<ZoneDto>(rows.Count);
            foreach (var row in rows)
            {
                ct.ThrowIfCancellationRequested();
                items.Add(new ZoneDto(
                    row.Id,
                    row.MemberOrchardId,
                    row.ZoneCode,
                    row.ZoneName,
                    GeoJsonPolygonParser.FromPolygon(row.ZonePolygon)!,
                    RowVersionHelper.ToBase64(row.RowVersion)));
            }

            return Result.Success(new ZoneMapListDto(items));
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    public async Task<PlantingRowDto?> GetPlantingRowByIdAsync(
        Guid orchardId,
        Guid zoneId,
        Guid rowId,
        Guid ownerId,
        CancellationToken ct = default)
    {
        var row = await context.PlantingRows
            .AsNoTracking()
            .Where(r => r.Id == rowId && r.ZoneId == zoneId && r.Zone!.MemberOrchardId == orchardId && r.Zone.MemberOrchard!.OwnerId == ownerId)
            .Select(r => new
            {
                r.Id,
                r.ZoneId,
                RowCode = EF.Property<string>(r, LegacyCatalogCodeConfiguration.RowCode),
                r.RowName,
                r.RowLineGeometry,
                r.RowVersion
            })
            .FirstOrDefaultAsync(ct);

        if (row is null)
        {
            return null;
        }

        return new PlantingRowDto
        {
            Id = row.Id,
            ZoneId = row.ZoneId,
            RowCode = row.RowCode,
            RowName = row.RowName,
            RowLineGeometry = GeoJsonLineStringParser.FromLineString(row.RowLineGeometry)!,
            RowVersion = RowVersionHelper.ToBase64(row.RowVersion)
        };
    }

    public async Task<PaginatedList<PlantingRowDto>> GetPlantingRowsPagedAsync(
        Guid orchardId,
        Guid zoneId,
        Guid ownerId,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
    {
        var query = context.PlantingRows
            .AsNoTracking()
            .Where(r => r.ZoneId == zoneId && r.Zone!.MemberOrchardId == orchardId && r.Zone.MemberOrchard!.OwnerId == ownerId);

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderBy(r => EF.Property<string>(r, LegacyCatalogCodeConfiguration.RowCode))
            .ThenBy(r => r.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new
            {
                r.Id,
                r.ZoneId,
                RowCode = EF.Property<string>(r, LegacyCatalogCodeConfiguration.RowCode),
                r.RowName,
                r.RowLineGeometry,
                r.RowVersion
            })
            .ToListAsync(ct);

        var dtos = items.Select(r => new PlantingRowDto
        {
            Id = r.Id,
            ZoneId = r.ZoneId,
            RowCode = r.RowCode,
            RowName = r.RowName,
            RowLineGeometry = GeoJsonLineStringParser.FromLineString(r.RowLineGeometry)!,
            RowVersion = RowVersionHelper.ToBase64(r.RowVersion)
        }).ToList();

        return new PaginatedList<PlantingRowDto>(dtos, totalCount, pageNumber, pageSize);
    }

    public async Task<PaginatedList<PlantingRowNameOptionDto>> GetPlantingRowNameOptionsAsync(
        Guid orchardId, Guid zoneId, Guid ownerId, string? searchTerm, int pageNumber, int pageSize, CancellationToken ct = default)
    {
        var query = context.PlantingRows.AsNoTracking()
            .Where(r => r.ZoneId == zoneId && r.Zone!.MemberOrchardId == orchardId && r.Zone.MemberOrchard!.OwnerId == ownerId);
        if (searchTerm is not null)
        {
            query = query.Where(r => r.RowName.Contains(searchTerm));
        }

        var totalCount = await query.CountAsync(ct);
        var rows = await query.OrderBy(r => r.RowName).ThenBy(r => r.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new { r.Id, r.ZoneId, r.RowName, r.RowLineGeometry, r.RowVersion })
            .ToListAsync(ct);
        var items = rows.Select(r => new PlantingRowNameOptionDto(
            r.Id, r.ZoneId, r.RowName, GeoJsonLineStringParser.FromLineString(r.RowLineGeometry)!)
        {
            RowVersion = RowVersionHelper.ToBase64(r.RowVersion)
        }).ToList();
        return new PaginatedList<PlantingRowNameOptionDto>(items, totalCount, pageNumber, pageSize);
    }

    public async Task<bool> ZoneBelongsToOrchardAsync(Guid orchardId, Guid zoneId, CancellationToken ct = default)
    {
        return await context.Zones
            .AsNoTracking()
            .AnyAsync(z => z.Id == zoneId && z.MemberOrchardId == orchardId, ct);
    }

    public async Task<bool> OrchardBelongsToOwnerAsync(Guid orchardId, Guid ownerId, CancellationToken ct = default)
    {
        return await context.MemberOrchards
            .AsNoTracking()
            .AnyAsync(o => o.Id == orchardId && o.OwnerId == ownerId, ct);
    }

    public async Task<Result<OrchardSpatialSummaryDto>> GetSpatialSummaryAsync(
        Guid orchardId,
        Guid ownerId,
        Guid? zoneId,
        Guid? varietyId,
        string? fruitType,
        bool includeRowBreakdown,
        Guid? fruitTypeId,
        CancellationToken ct = default)
    {
        var normalizedFruitType = OrchardSpatialSummaryCalculator.NormalizeFruitType(fruitType);

        await using var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var orchard = await context.MemberOrchards
            .AsNoTracking()
            .Where(o => o.Id == orchardId && o.OwnerId == ownerId)
            .Select(o => new
            {
                o.Id,
                o.OrchardName,
                HasBoundary = o.Boundary != null
            })
            .FirstOrDefaultAsync(ct);

        if (orchard is null)
        {
            return Result.Failure<OrchardSpatialSummaryDto>(MemberOrchardErrors.NotFound(orchardId));
        }

        if (zoneId.HasValue)
        {
            var targetZoneId = zoneId.Value;
            var zoneExists = await context.Zones
                .AsNoTracking()
                .AnyAsync(z => z.Id == targetZoneId && z.MemberOrchardId == orchardId, ct);

            if (!zoneExists)
            {
                return Result.Failure<OrchardSpatialSummaryDto>(ZoneErrors.NotFound(targetZoneId));
            }
        }

        if (varietyId.HasValue)
        {
            var targetVarietyId = varietyId.Value;
            var varietyExists = await context.Varieties
                .AsNoTracking()
                .AnyAsync(v => v.Id == targetVarietyId, ct);

            if (!varietyExists)
            {
                return Result.Failure<OrchardSpatialSummaryDto>(VarietyErrors.NotFound(targetVarietyId));
            }
        }

        if (normalizedFruitType is not null)
        {
            var fruitTypeExists = await context.FruitTypes
                .AsNoTracking()
                .AnyAsync(f => EF.Property<string>(f, LegacyCatalogCodeConfiguration.Code) == normalizedFruitType, ct);

            if (!fruitTypeExists)
            {
                return Result.Failure<OrchardSpatialSummaryDto>(
                    Error.NotFound(FruitTypeErrors.NotFoundCode, "The requested fruit type was not found."));
            }
        }

        if (fruitTypeId is { } targetFruitTypeId && !await context.FruitTypes.AsNoTracking()
            .AnyAsync(f => f.Id == targetFruitTypeId, ct))
        {
            return Result.Failure<OrchardSpatialSummaryDto>(FruitTypeErrors.NotFound(targetFruitTypeId));
        }

        if (!orchard.HasBoundary)
        {
            await transaction.CommitAsync(ct);
            return Result.Success(
                OrchardSpatialSummaryCalculator.BuildUnboundedSummary(
                    orchard.Id,
                    orchard.OrchardName,
                    zoneId,
                    varietyId,
                    normalizedFruitType,
                    fruitTypeId));
        }

        var zonesInScope = context.Zones
            .AsNoTracking()
            .Where(z => z.MemberOrchardId == orchardId);

        var rowsInScope = context.PlantingRows
            .AsNoTracking()
            .Where(r => r.Zone!.MemberOrchardId == orchardId);

        var positionsInScope = context.PlantPositions
            .AsNoTracking()
            .Where(p => p.PlantingRow!.Zone!.MemberOrchardId == orchardId);

        if (zoneId.HasValue)
        {
            var targetZoneId = zoneId.Value;
            zonesInScope = zonesInScope.Where(z => z.Id == targetZoneId);
            rowsInScope = rowsInScope.Where(r => r.ZoneId == targetZoneId);
            positionsInScope = positionsInScope.Where(p => p.PlantingRow!.ZoneId == targetZoneId);
        }

        var totalZonesInScope = await zonesInScope.CountAsync(ct);
        var totalRowsInScope = await rowsInScope.CountAsync(ct);
        var totalTreePositions = await positionsInScope.CountAsync(ct);
        var physicalOccupiedPositions = await positionsInScope
            .CountAsync(p => p.Plants.Any(pl => pl.LifecycleStatus == PlantLifecycleStatus.Active), ct);
        var physicalEmptyPositions = totalTreePositions - physicalOccupiedPositions;
        var physicalOccupancyRatePercentage =
            OrchardSpatialSummaryCalculator.CalculatePercentage(physicalOccupiedPositions, totalTreePositions);
        var hasSpatialData = totalZonesInScope > 0;

        var plantsInScope = context.Plants
            .AsNoTracking()
            .Where(pl => pl.PlantPosition!.PlantingRow!.Zone!.MemberOrchardId == orchardId);

        if (zoneId.HasValue)
        {
            var targetZoneId = zoneId.Value;
            plantsInScope = plantsInScope.Where(pl => pl.PlantPosition!.PlantingRow!.ZoneId == targetZoneId);
        }

        if (varietyId.HasValue)
        {
            var targetVarietyId = varietyId.Value;
            plantsInScope = plantsInScope.Where(pl => pl.VarietyId == targetVarietyId);
        }

        if (normalizedFruitType is not null)
        {
            plantsInScope = plantsInScope.Where(pl => EF.Property<string>(pl.Variety!.FruitType!, LegacyCatalogCodeConfiguration.Code) == normalizedFruitType);
        }

        if (fruitTypeId is { } matchingFruitTypeId)
        {
            plantsInScope = plantsInScope.Where(pl => pl.Variety!.FruitTypeId == matchingFruitTypeId);
        }

        var lifecycleCounts = await plantsInScope
            .GroupBy(pl => pl.LifecycleStatus)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        var activeCount = 0;
        var deadCount = 0;
        var removedCount = 0;
        var endedCount = 0;
        foreach (var entry in lifecycleCounts)
        {
            switch (entry.Status)
            {
                case PlantLifecycleStatus.Active:
                    activeCount = entry.Count;
                    break;
                case PlantLifecycleStatus.Dead:
                    deadCount = entry.Count;
                    break;
                case PlantLifecycleStatus.Removed:
                    removedCount = entry.Count;
                    break;
                case PlantLifecycleStatus.Ended:
                    endedCount = entry.Count;
                    break;
            }
        }

        var totalHistoricalPlantsCount = activeCount + deadCount + removedCount + endedCount;

        var activePlantsInScope = plantsInScope
            .Where(pl => pl.LifecycleStatus == PlantLifecycleStatus.Active);

        var totalVarietiesInScope = await activePlantsInScope
            .Select(pl => pl.VarietyId)
            .Distinct()
            .CountAsync(ct);

        var rawVarietyGroups = await activePlantsInScope
            .GroupBy(pl => new
            {
                pl.VarietyId,
                VarietyCode = EF.Property<string>(pl.Variety!, LegacyCatalogCodeConfiguration.Code),
                VarietyName = pl.Variety!.Name,
                FruitTypeCode = EF.Property<string>(pl.Variety!.FruitType!, LegacyCatalogCodeConfiguration.Code),
                FruitTypeName = pl.Variety != null && pl.Variety.FruitType != null ? pl.Variety.FruitType.Name : string.Empty
            })
            .Select(g => new
            {
                g.Key.VarietyId,
                g.Key.VarietyCode,
                g.Key.VarietyName,
                g.Key.FruitTypeCode,
                g.Key.FruitTypeName,
                ActivePlantCount = g.Count()
            })
            .OrderByDescending(g => g.ActivePlantCount)
            .ThenBy(g => g.VarietyName)
            .ThenBy(g => g.VarietyId)
            .Take(_maxVarietyBreakdownCount)
            .ToListAsync(ct);

        var varietyBreakdown = rawVarietyGroups
            .Select(g => new SpatialVarietyBreakdownDto(
                g.VarietyId,
                g.VarietyCode,
                g.VarietyName,
                g.FruitTypeCode,
                g.FruitTypeName,
                g.ActivePlantCount,
                OrchardSpatialSummaryCalculator.CalculatePercentage(g.ActivePlantCount, physicalOccupiedPositions),
                OrchardSpatialSummaryCalculator.BuildVarietyLocateCriteria(
                    zoneId, g.VarietyId, fruitTypeId.HasValue ? normalizedFruitType : g.FruitTypeCode, fruitTypeId)))
            .ToList();

        var totalFruitTypesInScope = await activePlantsInScope
            .Select(pl => EF.Property<string>(pl.Variety!.FruitType!, LegacyCatalogCodeConfiguration.Code))
            .Distinct()
            .CountAsync(ct);

        var rawFruitTypeGroups = await activePlantsInScope
            .GroupBy(pl => new
            {
                FruitTypeCode = EF.Property<string>(pl.Variety!.FruitType!, LegacyCatalogCodeConfiguration.Code),
                FruitTypeName = pl.Variety != null && pl.Variety.FruitType != null ? pl.Variety.FruitType.Name : string.Empty
            })
            .Select(g => new
            {
                g.Key.FruitTypeCode,
                g.Key.FruitTypeName,
                ActivePlantCount = g.Count()
            })
            .OrderByDescending(g => g.ActivePlantCount)
            .ThenBy(g => g.FruitTypeName)
            .ThenBy(g => g.FruitTypeCode)
            .Take(_maxFruitTypeBreakdownCount)
            .ToListAsync(ct);

        Dictionary<string, int> varietyCountsByFruitCode;
        if (rawFruitTypeGroups.Count == 0)
        {
            varietyCountsByFruitCode = new Dictionary<string, int>(StringComparer.Ordinal);
        }
        else
        {
            var topFruitCodes = rawFruitTypeGroups.Select(g => g.FruitTypeCode).ToArray();
            var fruitVarietyPairs = await activePlantsInScope
                .Where(pl => topFruitCodes.Contains(EF.Property<string>(pl.Variety!.FruitType!, LegacyCatalogCodeConfiguration.Code)))
                .Select(pl => new
                {
                    FruitTypeCode = EF.Property<string>(pl.Variety!.FruitType!, LegacyCatalogCodeConfiguration.Code),
                    pl.VarietyId
                })
                .Distinct()
                .ToListAsync(ct);

            varietyCountsByFruitCode = fruitVarietyPairs
                .GroupBy(x => x.FruitTypeCode, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        }

        var fruitTypeBreakdown = rawFruitTypeGroups
            .Select(g => new SpatialFruitTypeBreakdownDto(
                g.FruitTypeCode,
                g.FruitTypeName,
                g.ActivePlantCount,
                OrchardSpatialSummaryCalculator.CalculatePercentage(g.ActivePlantCount, physicalOccupiedPositions),
                varietyCountsByFruitCode.GetValueOrDefault(g.FruitTypeCode, 0),
                OrchardSpatialSummaryCalculator.BuildFruitTypeLocateCriteria(
                    zoneId, varietyId, fruitTypeId.HasValue ? normalizedFruitType : g.FruitTypeCode, fruitTypeId)))
            .ToList();

        var hasVarietyFilter = varietyId.HasValue;
        var filterVarietyId = varietyId.GetValueOrDefault();
        var hasFruitTypeFilter = normalizedFruitType is not null;
        var filterFruitType = normalizedFruitType ?? string.Empty;
        var hasFruitTypeIdFilter = fruitTypeId.HasValue;
        var filterFruitTypeId = fruitTypeId.GetValueOrDefault();

        var rawZones = await zonesInScope
            .OrderBy(z => EF.Property<string>(z, LegacyCatalogCodeConfiguration.ZoneCode))
            .ThenBy(z => z.Id)
            .Take(_maxZoneBreakdownCount)
            .Select(z => new
            {
                z.Id,
                ZoneCode = EF.Property<string>(z, LegacyCatalogCodeConfiguration.ZoneCode),
                z.ZoneName,
                RowCount = z.PlantingRows.Count(),
                TotalPositions = context.PlantPositions.Count(p => p.PlantingRow!.ZoneId == z.Id),
                OccupiedPositions = context.PlantPositions.Count(p =>
                    p.PlantingRow!.ZoneId == z.Id &&
                    p.Plants.Any(pl => pl.LifecycleStatus == PlantLifecycleStatus.Active)),
                ActivePlantCount = context.Plants.Count(pl =>
                    pl.PlantPosition!.PlantingRow!.ZoneId == z.Id &&
                    pl.LifecycleStatus == PlantLifecycleStatus.Active &&
                    (!hasVarietyFilter || pl.VarietyId == filterVarietyId) &&
                    (!hasFruitTypeFilter || EF.Property<string>(pl.Variety!.FruitType!, LegacyCatalogCodeConfiguration.Code) == filterFruitType) &&
                    (!hasFruitTypeIdFilter || pl.Variety!.FruitTypeId == filterFruitTypeId))
            })
            .ToListAsync(ct);

        var zoneBreakdown = rawZones
            .Select(z => new SpatialZoneBreakdownDto(
                z.Id,
                z.ZoneCode,
                z.ZoneName,
                z.RowCount,
                z.TotalPositions,
                z.OccupiedPositions,
                z.TotalPositions - z.OccupiedPositions,
                z.ActivePlantCount,
                OrchardSpatialSummaryCalculator.BuildZoneLocateCriteria(z.Id)))
            .ToList();

        List<SpatialRowBreakdownDto> rowBreakdown;
        if (includeRowBreakdown)
        {
            var rawRows = await rowsInScope
                .OrderBy(r => EF.Property<string>(r.Zone!, LegacyCatalogCodeConfiguration.ZoneCode))
                .ThenBy(r => EF.Property<string>(r, LegacyCatalogCodeConfiguration.RowCode))
                .ThenBy(r => r.Id)
                .Take(_maxRowBreakdownCount)
                .Select(r => new
                {
                    r.Id,
                    r.ZoneId,
                    ZoneCode = EF.Property<string>(r.Zone!, LegacyCatalogCodeConfiguration.ZoneCode),
                    RowCode = EF.Property<string>(r, LegacyCatalogCodeConfiguration.RowCode),
                    r.RowName,
                    TotalPositions = context.PlantPositions.Count(p => p.PlantingRowId == r.Id),
                    OccupiedPositions = context.PlantPositions.Count(p =>
                        p.PlantingRowId == r.Id &&
                        p.Plants.Any(pl => pl.LifecycleStatus == PlantLifecycleStatus.Active)),
                    ActivePlantCount = context.Plants.Count(pl =>
                        pl.PlantPosition!.PlantingRowId == r.Id &&
                        pl.LifecycleStatus == PlantLifecycleStatus.Active &&
                        (!hasVarietyFilter || pl.VarietyId == filterVarietyId) &&
                        (!hasFruitTypeFilter || EF.Property<string>(pl.Variety!.FruitType!, LegacyCatalogCodeConfiguration.Code) == filterFruitType) &&
                    (!hasFruitTypeIdFilter || pl.Variety!.FruitTypeId == filterFruitTypeId))
                })
                .ToListAsync(ct);

            rowBreakdown = rawRows
                .Select(r => new SpatialRowBreakdownDto(
                    r.Id,
                    r.ZoneId,
                    r.ZoneCode,
                    r.RowCode,
                    r.RowName,
                    r.TotalPositions,
                    r.OccupiedPositions,
                    r.TotalPositions - r.OccupiedPositions,
                    r.ActivePlantCount,
                    OrchardSpatialSummaryCalculator.BuildRowLocateCriteria(r.ZoneId, r.Id)))
                .ToList();
        }
        else
        {
            rowBreakdown = [];
        }

        await transaction.CommitAsync(ct);

        return Result.Success(new OrchardSpatialSummaryDto(
            OrchardId: orchard.Id,
            OrchardName: orchard.OrchardName,
            HasBoundary: true,
            HasSpatialData: hasSpatialData,
            FilterApplied: new SpatialFilterAppliedDto(zoneId, varietyId, normalizedFruitType, fruitTypeId),
            PhysicalMetrics: new SpatialPhysicalMetricsDto(
                TotalZones: totalZonesInScope,
                TotalPlantingRows: totalRowsInScope,
                TotalTreePositions: totalTreePositions,
                PhysicalOccupiedPositions: physicalOccupiedPositions,
                PhysicalEmptyPositions: physicalEmptyPositions,
                PhysicalOccupancyRatePercentage: physicalOccupancyRatePercentage,
                EmptyPositionsLocateCriteria: OrchardSpatialSummaryCalculator.BuildEmptyPositionsLocateCriteria(zoneId)),
            FilteredPlantMetrics: new SpatialFilteredPlantMetricsDto(
                MatchingActivePlantsCount: activeCount,
                MatchingPlantsLifecycleBreakdown: new SpatialPlantsLifecycleBreakdownDto(
                    ActiveCount: activeCount,
                    DeadCount: deadCount,
                    RemovedCount: removedCount,
                    EndedCount: endedCount,
                    TotalHistoricalPlantsCount: totalHistoricalPlantsCount,
                    DeadPlantsLocateCriteria: OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(
                        zoneId, varietyId, normalizedFruitType, PlantLifecycleStatus.Dead, fruitTypeId),
                    RemovedPlantsLocateCriteria: OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(
                        zoneId, varietyId, normalizedFruitType, PlantLifecycleStatus.Removed, fruitTypeId),
                    EndedPlantsLocateCriteria: OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(
                        zoneId, varietyId, normalizedFruitType, PlantLifecycleStatus.Ended, fruitTypeId))),
            VarietyBreakdown: varietyBreakdown,
            FruitTypeBreakdown: fruitTypeBreakdown,
            ZoneBreakdown: zoneBreakdown,
            RowBreakdown: rowBreakdown,
            TotalZonesInScope: totalZonesInScope,
            TotalRowsInScope: totalRowsInScope,
            TotalVarietiesInScope: totalVarietiesInScope,
            TotalFruitTypesInScope: totalFruitTypesInScope,
            IsZoneBreakdownTruncated: totalZonesInScope > _maxZoneBreakdownCount,
            IsRowBreakdownTruncated: includeRowBreakdown && totalRowsInScope > _maxRowBreakdownCount,
            IsVarietyBreakdownTruncated: totalVarietiesInScope > _maxVarietyBreakdownCount,
            IsFruitTypeBreakdownTruncated: totalFruitTypesInScope > _maxFruitTypeBreakdownCount));
    }
}
