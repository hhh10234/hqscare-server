using System.Data;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.DTOs;
using HQSCare.Domain.Common;
using HQSCare.Domain.Errors;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class OrchardQueries(ApplicationDbContext context) : IOrchardQueries
{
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
                z.ZoneCode,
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
            .OrderBy(z => z.ZoneCode)
            .ThenBy(z => z.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(z => new
            {
                z.Id,
                z.MemberOrchardId,
                z.ZoneCode,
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
                .OrderBy(z => z.ZoneCode)
                .ThenBy(z => z.Id)
                .Select(z => new
                {
                    z.Id,
                    z.MemberOrchardId,
                    z.ZoneCode,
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
                r.RowCode,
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
            .OrderBy(r => r.RowCode)
            .ThenBy(r => r.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(r => new
            {
                r.Id,
                r.ZoneId,
                r.RowCode,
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
}
