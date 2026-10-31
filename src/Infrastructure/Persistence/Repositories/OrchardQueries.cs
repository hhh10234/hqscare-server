using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Orchards;
using HQSCare.Application.Features.Orchards.Common;
using HQSCare.Application.Features.Orchards.DTOs;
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

    public async Task<bool> OrchardBelongsToOwnerAsync(Guid orchardId, Guid ownerId, CancellationToken ct = default)
    {
        return await context.MemberOrchards
            .AsNoTracking()
            .AnyAsync(o => o.Id == orchardId && o.OwnerId == ownerId, ct);
    }
}
