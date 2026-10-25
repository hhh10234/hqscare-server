using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class ZoneRepository(ApplicationDbContext context) : IZoneRepository
{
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
}
