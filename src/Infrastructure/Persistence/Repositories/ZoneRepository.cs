using HQSCare.Application.Features.OrchardMap;
using HQSCare.Application.Features.OrchardMap.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class ZoneRepository(ApplicationDbContext context) : IZoneRepository, IOrchardMapQueries
{
    // Write-side (IZoneRepository)
    public async Task<Zone?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Zones
            .Include(z => z.PlantingRows)
            .FirstOrDefaultAsync(z => z.Id == id, ct);
    }

    public async Task<IReadOnlyList<Zone>> GetByMemberOrchardIdAsync(Guid memberOrchardId, CancellationToken ct = default)
    {
        return await context.Zones
            .Where(z => z.MemberOrchardId == memberOrchardId)
            .ToListAsync(ct);
    }

    public async Task AddAsync(Zone zone, CancellationToken ct = default)
    {
        await context.Zones.AddAsync(zone, ct);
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
}
