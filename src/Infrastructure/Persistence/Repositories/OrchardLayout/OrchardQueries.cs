using System.Data;
using AutoMapper;
using AutoMapper.QueryableExtensions;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.Contracts;
using HQSCare.Domain.Common;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class OrchardQueries(ApplicationDbContext context, IMapper mapper) : IOrchardQueries
{
    private const int _maxZoneBreakdownCount = 50;
    private const int _maxVarietyBreakdownCount = 50;
    private const int _maxFruitTypeBreakdownCount = 20;
    private const int _maxRowBreakdownCount = 200;

    public async Task<BoundaryResponse?> GetBoundaryAsync(Guid orchardId, Guid ownerId, CancellationToken ct = default)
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

        return new BoundaryResponse
        {
            OrchardId = orchard.Id,
            Boundary = GeoJsonPolygonParser.FromPolygon(orchard.Boundary),
            RowVersion = RowVersionHelper.ToBase64(orchard.RowVersion)
        };
    }

    public async Task<ZoneResponse?> GetZoneByIdAsync(Guid orchardId, Guid zoneId, Guid ownerId, CancellationToken ct = default)
    {
        var zone = await context.Zones
            .AsNoTracking()
            .Where(z => z.Id == zoneId && z.MemberOrchardId == orchardId && z.MemberOrchard!.OwnerId == ownerId)
            .Select(z => new
            {
                z.Id,
                z.MemberOrchardId,
                z.ZoneName,
                z.ZonePolygon,
                z.RowVersion
            })
            .FirstOrDefaultAsync(ct);

        if (zone is null)
        {
            return null;
        }

        return new ZoneResponse
        {
            Id = zone.Id,
            OrchardId = zone.MemberOrchardId,
            ZoneName = zone.ZoneName,
            ZonePolygon = GeoJsonPolygonParser.FromPolygon(zone.ZonePolygon)!,
            RowVersion = RowVersionHelper.ToBase64(zone.RowVersion)
        };
    }

    public async Task<PaginatedList<ZoneResponse>> GetZonesPagedAsync(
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
            .OrderBy(z => z.ZoneName)
            .ThenBy(z => z.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(z => new
            {
                z.Id,
                z.MemberOrchardId,
                z.ZoneName,
                z.ZonePolygon,
                z.RowVersion
            })
            .ToListAsync(ct);

        var dtos = items.Select(z => new ZoneResponse
        {
            Id = z.Id,
            OrchardId = z.MemberOrchardId,
            ZoneName = z.ZoneName,
            ZonePolygon = GeoJsonPolygonParser.FromPolygon(z.ZonePolygon)!,
            RowVersion = RowVersionHelper.ToBase64(z.RowVersion)
        }).ToList();

        return new PaginatedList<ZoneResponse>(dtos, totalCount, pageNumber, pageSize);
    }

    public async Task<PaginatedList<ZoneNameOptionResponse>> GetZoneNameOptionsAsync(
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
        var items = rows.Select(z => new ZoneNameOptionResponse(
            z.Id, z.MemberOrchardId, z.ZoneName, GeoJsonPolygonParser.FromPolygon(z.ZonePolygon)!,
            RowVersionHelper.ToBase64(z.RowVersion))).ToList();
        return new PaginatedList<ZoneNameOptionResponse>(items, totalCount, pageNumber, pageSize);
    }

    public async Task<Result<ZoneMapListResponse>> GetAllZonesAsync(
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
                return Result.Failure<ZoneMapListResponse>(MemberOrchardErrors.NotFound(orchardId));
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
                return Result.Failure<ZoneMapListResponse>(ZoneErrors.MapReadLimitExceeded);
            }

            if (zoneCount == 0L)
            {
                await transaction.CommitAsync(ct);
                return Result.Success(new ZoneMapListResponse([]));
            }

            var rows = await context.Zones
                .AsNoTracking()
                .Where(z => z.MemberOrchardId == orchardId)
                .OrderBy(z => z.ZoneName)
                .ThenBy(z => z.Id)
                .Select(z => new
                {
                    z.Id,
                    z.MemberOrchardId,
                    z.ZoneName,
                    z.ZonePolygon,
                    z.RowVersion
                })
                .ToListAsync(ct);

            await transaction.CommitAsync(ct);
            await transaction.DisposeAsync();
            transaction = null;

            var items = new List<ZoneResponse>(rows.Count);
            foreach (var row in rows)
            {
                ct.ThrowIfCancellationRequested();
                items.Add(new ZoneResponse(
                    row.Id,
                    row.MemberOrchardId,
                    row.ZoneName,
                    GeoJsonPolygonParser.FromPolygon(row.ZonePolygon)!,
                    RowVersionHelper.ToBase64(row.RowVersion)));
            }

            return Result.Success(new ZoneMapListResponse(items));
        }
        finally
        {
            if (transaction is not null)
            {
                await transaction.DisposeAsync();
            }
        }
    }

    public async Task<PlantingRowResponse?> GetPlantingRowByIdAsync(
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
                r.RowName,
                r.RowLineGeometry,
                r.RowVersion
            })
            .FirstOrDefaultAsync(ct);

        if (row is null)
        {
            return null;
        }

        return new PlantingRowResponse
        {
            Id = row.Id,
            ZoneId = row.ZoneId,
            RowName = row.RowName,
            RowLineGeometry = GeoJsonLineStringParser.FromLineString(row.RowLineGeometry)!,
            RowVersion = RowVersionHelper.ToBase64(row.RowVersion)
        };
    }

    public async Task<PaginatedList<PlantingRowResponse>> GetPlantingRowsPagedAsync(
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
            .OrderBy(r => r.RowName)
            .ThenBy(r => r.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new
            {
                r.Id,
                r.ZoneId,
                r.RowName,
                r.RowLineGeometry,
                r.RowVersion
            })
            .ToListAsync(ct);

        var dtos = items.Select(r => new PlantingRowResponse
        {
            Id = r.Id,
            ZoneId = r.ZoneId,
            RowName = r.RowName,
            RowLineGeometry = GeoJsonLineStringParser.FromLineString(r.RowLineGeometry)!,
            RowVersion = RowVersionHelper.ToBase64(r.RowVersion)
        }).ToList();

        return new PaginatedList<PlantingRowResponse>(dtos, totalCount, pageNumber, pageSize);
    }

    public async Task<PaginatedList<PlantingRowNameOptionResponse>> GetPlantingRowNameOptionsAsync(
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
        var items = rows.Select(r => new PlantingRowNameOptionResponse(
            r.Id, r.ZoneId, r.RowName, GeoJsonLineStringParser.FromLineString(r.RowLineGeometry)!)
        {
            RowVersion = RowVersionHelper.ToBase64(r.RowVersion)
        }).ToList();
        return new PaginatedList<PlantingRowNameOptionResponse>(items, totalCount, pageNumber, pageSize);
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

    public async Task<Result<OrchardSpatialSummaryResponse>> GetSpatialSummaryAsync(
        Guid orchardId,
        Guid ownerId,
        Guid? zoneId,
        Guid? varietyId,
        bool includeRowBreakdown,
        Guid? fruitTypeId,
        CancellationToken ct = default)
    {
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
            return Result.Failure<OrchardSpatialSummaryResponse>(MemberOrchardErrors.NotFound(orchardId));
        }

        if (zoneId.HasValue)
        {
            var targetZoneId = zoneId.Value;
            var zoneExists = await context.Zones
                .AsNoTracking()
                .AnyAsync(z => z.Id == targetZoneId && z.MemberOrchardId == orchardId, ct);

            if (!zoneExists)
            {
                return Result.Failure<OrchardSpatialSummaryResponse>(ZoneErrors.NotFound(targetZoneId));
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
                return Result.Failure<OrchardSpatialSummaryResponse>(VarietyErrors.NotFound(targetVarietyId));
            }
        }

        if (fruitTypeId is { } targetFruitTypeId && !await context.FruitTypes.AsNoTracking()
            .AnyAsync(f => f.Id == targetFruitTypeId, ct))
        {
            return Result.Failure<OrchardSpatialSummaryResponse>(FruitTypeErrors.NotFound(targetFruitTypeId));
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
        var hasZoneFilter = zoneId.HasValue ? 1 : 0;
        var zoneFilterId = zoneId.GetValueOrDefault();
        var positionSummaryRows = await context.Database
            .SqlQuery<SpatialPositionSummaryCounts>($"""
                SELECT
                    COUNT([src].[PositionId]) AS [TotalTreePositions],
                    COALESCE(SUM([src].[IsOccupied]), 0) AS [PhysicalOccupiedPositions],
                    COALESCE(MAX([src].[HasProbe]), 0) AS [PlantsLockProbe]
                FROM (
                    SELECT
                        [p].[Id] AS [PositionId],
                        CASE
                            WHEN [p].[Id] IS NOT NULL AND EXISTS (
                                SELECT 1
                                FROM [dbo].[Plants] AS [pl] WITH (TABLOCK, HOLDLOCK)
                                WHERE [pl].[PlantPositionId] = [p].[Id]
                                  AND [pl].[LifecycleStatus] = 'Active')
                            THEN 1
                            ELSE 0
                        END AS [IsOccupied],
                        CASE
                            WHEN [p].[Id] IS NULL AND EXISTS (
                                SELECT 1
                                FROM [dbo].[Plants] AS [plProbe] WITH (TABLOCK, HOLDLOCK)
                                WHERE [plProbe].[PlantPositionId] = [o].[Id]
                                  AND [plProbe].[LifecycleStatus] = 'Active')
                            THEN 1
                            ELSE 0
                        END AS [HasProbe]
                    FROM [dbo].[MemberOrchards] AS [o] WITH (HOLDLOCK)
                    LEFT JOIN [dbo].[Zones] AS [z] WITH (HOLDLOCK)
                        ON [z].[MemberOrchardId] = [o].[Id]
                        AND ({hasZoneFilter} = 0 OR [z].[Id] = {zoneFilterId})
                    LEFT JOIN [dbo].[PlantingRows] AS [r] WITH (HOLDLOCK)
                        ON [r].[ZoneId] = [z].[Id]
                    LEFT JOIN [dbo].[PlantPositions] AS [p] WITH (HOLDLOCK)
                        ON [p].[PlantingRowId] = [r].[Id]
                    WHERE [o].[Id] = {orchardId}
                ) AS [src]
                """)
            .ToListAsync(ct);
        var positionSummaryCounts = positionSummaryRows.Single();
        _ = positionSummaryCounts.PlantsLockProbe;
        var totalTreePositions = positionSummaryCounts.TotalTreePositions;
        var physicalOccupiedPositions = positionSummaryCounts.PhysicalOccupiedPositions;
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
                VarietyName = pl.Variety!.Name,
                FruitTypeId = pl.Variety!.FruitTypeId,
                FruitTypeName = pl.Variety != null && pl.Variety.FruitType != null ? pl.Variety.FruitType.Name : string.Empty
            })
            .Select(g => new
            {
                g.Key.VarietyId,
                g.Key.VarietyName,
                g.Key.FruitTypeId,
                g.Key.FruitTypeName,
                ActivePlantCount = g.Count()
            })
            .OrderByDescending(g => g.ActivePlantCount)
            .ThenBy(g => g.VarietyName)
            .ThenBy(g => g.VarietyId)
            .Take(_maxVarietyBreakdownCount)
            .ToListAsync(ct);

        var varietyBreakdown = rawVarietyGroups
            .Select(g => new SpatialVarietyBreakdownResponse(
                g.VarietyId,
                g.VarietyName,
                g.FruitTypeId,
                g.FruitTypeName,
                g.ActivePlantCount,
                OrchardSpatialSummaryCalculator.CalculatePercentage(g.ActivePlantCount, physicalOccupiedPositions),
                OrchardSpatialSummaryCalculator.BuildVarietyLocateCriteria(
                    zoneId, g.VarietyId, g.FruitTypeId)))
            .ToList();

        var totalFruitTypesInScope = await activePlantsInScope
            .Select(pl => pl.Variety!.FruitTypeId)
            .Distinct()
            .CountAsync(ct);

        var rawFruitTypeGroups = await activePlantsInScope
            .GroupBy(pl => new
            {
                FruitTypeId = pl.Variety!.FruitTypeId,
                FruitTypeName = pl.Variety != null && pl.Variety.FruitType != null ? pl.Variety.FruitType.Name : string.Empty
            })
            .Select(g => new
            {
                g.Key.FruitTypeId,
                g.Key.FruitTypeName,
                ActivePlantCount = g.Count()
            })
            .OrderByDescending(g => g.ActivePlantCount)
            .ThenBy(g => g.FruitTypeName)
            .ThenBy(g => g.FruitTypeId)
            .Take(_maxFruitTypeBreakdownCount)
            .ToListAsync(ct);

        var topFruitIds = rawFruitTypeGroups.Select(g => g.FruitTypeId).ToArray();
        var varietyCountsByFruitId = topFruitIds.Length == 0
            ? new Dictionary<Guid, int>()
            : await activePlantsInScope
                .Where(pl => topFruitIds.Contains(pl.Variety!.FruitTypeId))
                .GroupBy(pl => pl.Variety!.FruitTypeId)
                .Select(g => new { FruitTypeId = g.Key, Count = g.Select(pl => pl.VarietyId).Distinct().Count() })
                .ToDictionaryAsync(g => g.FruitTypeId, g => g.Count, ct);

        var fruitTypeBreakdown = rawFruitTypeGroups
            .Select(g => new SpatialFruitTypeBreakdownResponse(
                g.FruitTypeId,
                g.FruitTypeName,
                g.ActivePlantCount,
                OrchardSpatialSummaryCalculator.CalculatePercentage(g.ActivePlantCount, physicalOccupiedPositions),
                varietyCountsByFruitId.GetValueOrDefault(g.FruitTypeId, 0),
                OrchardSpatialSummaryCalculator.BuildFruitTypeLocateCriteria(
                    zoneId, varietyId, g.FruitTypeId)))
            .ToList();

        var hasVarietyFilter = varietyId.HasValue;
        var filterVarietyId = varietyId.GetValueOrDefault();
        var hasFruitTypeIdFilter = fruitTypeId.HasValue;
        var filterFruitTypeId = fruitTypeId.GetValueOrDefault();

        var rawZones = await zonesInScope
            .OrderBy(z => z.ZoneName)
            .ThenBy(z => z.Id)
            .Take(_maxZoneBreakdownCount)
            .Select(z => new
            {
                z.Id,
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
                    (!hasFruitTypeIdFilter || pl.Variety!.FruitTypeId == filterFruitTypeId))
            })
            .ToListAsync(ct);

        var zoneBreakdown = rawZones
            .Select(z => new SpatialZoneBreakdownResponse(
                z.Id,
                z.ZoneName,
                z.RowCount,
                z.TotalPositions,
                z.OccupiedPositions,
                z.TotalPositions - z.OccupiedPositions,
                z.ActivePlantCount,
                OrchardSpatialSummaryCalculator.BuildZoneLocateCriteria(z.Id)))
            .ToList();

        List<SpatialRowBreakdownResponse> rowBreakdown;
        if (includeRowBreakdown)
        {
            var rawRows = await rowsInScope
                .OrderBy(r => r.Zone!.ZoneName)
                .ThenBy(r => r.RowName)
                .ThenBy(r => r.Id)
                .Take(_maxRowBreakdownCount)
                .Select(r => new
                {
                    r.Id,
                    r.ZoneId,
                    ZoneName = r.Zone!.ZoneName,
                    r.RowName,
                    TotalPositions = context.PlantPositions.Count(p => p.PlantingRowId == r.Id),
                    OccupiedPositions = context.PlantPositions.Count(p =>
                        p.PlantingRowId == r.Id &&
                        p.Plants.Any(pl => pl.LifecycleStatus == PlantLifecycleStatus.Active)),
                    ActivePlantCount = context.Plants.Count(pl =>
                        pl.PlantPosition!.PlantingRowId == r.Id &&
                        pl.LifecycleStatus == PlantLifecycleStatus.Active &&
                        (!hasVarietyFilter || pl.VarietyId == filterVarietyId) &&
                        (!hasFruitTypeIdFilter || pl.Variety!.FruitTypeId == filterFruitTypeId))
                })
                .ToListAsync(ct);

            rowBreakdown = rawRows
                .Select(r => new SpatialRowBreakdownResponse(
                    r.Id,
                    r.ZoneId,
                    r.ZoneName,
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

        return Result.Success(new OrchardSpatialSummaryResponse(
            OrchardId: orchard.Id,
            OrchardName: orchard.OrchardName,
            HasBoundary: true,
            HasSpatialData: hasSpatialData,
            FilterApplied: new SpatialFilterAppliedResponse(zoneId, varietyId, fruitTypeId),
            PhysicalMetrics: new SpatialPhysicalMetricsResponse(
                TotalZones: totalZonesInScope,
                TotalPlantingRows: totalRowsInScope,
                TotalTreePositions: totalTreePositions,
                PhysicalOccupiedPositions: physicalOccupiedPositions,
                PhysicalEmptyPositions: physicalEmptyPositions,
                PhysicalOccupancyRatePercentage: physicalOccupancyRatePercentage,
                EmptyPositionsLocateCriteria: OrchardSpatialSummaryCalculator.BuildEmptyPositionsLocateCriteria(zoneId)),
            FilteredPlantMetrics: new SpatialFilteredPlantMetricsResponse(
                MatchingActivePlantsCount: activeCount,
                MatchingPlantsLifecycleBreakdown: new SpatialPlantsLifecycleBreakdownResponse(
                    ActiveCount: activeCount,
                    DeadCount: deadCount,
                    RemovedCount: removedCount,
                    EndedCount: endedCount,
                    TotalHistoricalPlantsCount: totalHistoricalPlantsCount,
                    DeadPlantsLocateCriteria: OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(
                        zoneId, varietyId, PlantLifecycleStatus.Dead, fruitTypeId),
                    RemovedPlantsLocateCriteria: OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(
                        zoneId, varietyId, PlantLifecycleStatus.Removed, fruitTypeId),
                    EndedPlantsLocateCriteria: OrchardSpatialSummaryCalculator.BuildLifecyclePlantLocateCriteria(
                        zoneId, varietyId, PlantLifecycleStatus.Ended, fruitTypeId))),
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

    public async Task<PaginatedList<OrchardLayoutVersionSummaryResponse>> GetLayoutVersionsPagedAsync(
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
            .ProjectTo<OrchardLayoutVersionSummaryResponse>(mapper.ConfigurationProvider)
            .ToListAsync(ct);

        return new PaginatedList<OrchardLayoutVersionSummaryResponse>(items, totalCount, pageNumber, pageSize);
    }

    public async Task<Result<OrchardLayoutVersionDetailResponse>> GetLayoutVersionDetailByIdAsync(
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
            return Result.Failure<OrchardLayoutVersionDetailResponse>(OrchardLayoutVersionErrors.NotFound(versionId));
        }

        var payloadResult = OrchardLayoutSnapshotSerializer.Decompress(row.CompressedPayload);
        if (payloadResult.IsFailure)
        {
            return Result.Failure<OrchardLayoutVersionDetailResponse>(payloadResult.Error);
        }

        var payload = payloadResult.Value;
        return Result.Success(new OrchardLayoutVersionDetailResponse(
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

    private sealed class SpatialPositionSummaryCounts
    {
        public int TotalTreePositions { get; init; }
        public int PhysicalOccupiedPositions { get; init; }
        public int PlantsLockProbe { get; init; }
    }
}
