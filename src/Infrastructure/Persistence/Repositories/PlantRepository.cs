using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class PlantRepository(ApplicationDbContext context) : IPlantRepository
{
    public async Task<Plant?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Plants
            .Include(p => p.Variety)
            .Include(p => p.PlantPosition)
            .FirstOrDefaultAsync(p => p.Id == id, ct);
    }

    public async Task<Plant?> GetOwnedByIdAsync(Guid id, Guid ownerId, CancellationToken ct = default)
    {
        return await context.Plants
            .FirstOrDefaultAsync(
                p => p.Id == id && p.PlantPosition!.PlantingRow!.Zone!.MemberOrchard!.OwnerId == ownerId,
                ct);
    }

    public async Task<Plant?> GetActiveByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default)
    {
        return await context.Plants
            .FirstOrDefaultAsync(p => p.PlantPositionId == plantPositionId && p.LifecycleStatus == PlantLifecycleStatus.Active, ct);
    }

    public async Task<IReadOnlyList<Plant>> GetHistoryByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default)
    {
        return await context.Plants
            .Where(p => p.PlantPositionId == plantPositionId)
            .OrderByDescending(p => p.StatusEffectiveDate)
            .ToListAsync(ct);
    }

    public async Task AddAsync(Plant plant, CancellationToken ct = default)
    {
        await context.Plants.AddAsync(plant, ct);
    }
}
