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
}
