using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class PlantRepository(ApplicationDbContext context) : IPlantRepository, IPlantQueries
{
    private const int _maxOpenTasks = 100;

    // Write-side (IPlantRepository)
    public async Task<Plant?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Plants
            .Include(p => p.Variety)
            .Include(p => p.PlantPosition)
            .FirstOrDefaultAsync(p => p.Id == id, ct);
    }

    public async Task<Plant?> GetActiveByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default)
    {
        return await context.Plants
            .FirstOrDefaultAsync(p => p.PlantPositionId == plantPositionId && p.LifecycleStatus == PlantLifecycleStatus.Active, ct);
    }

    public async Task<IReadOnlyList<Plant>> GetHistoryByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default)
    {
        return await OrderNewestFirst(context.Plants.Where(p => p.PlantPositionId == plantPositionId)).ToListAsync(ct);
    }

    public async Task<Plant?> GetLatestByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default)
    {
        return await OrderNewestFirst(context.Plants.Where(p => p.PlantPositionId == plantPositionId)).FirstOrDefaultAsync(ct);
    }

    public async Task AddAsync(Plant plant, CancellationToken ct = default)
    {
        await context.Plants.AddAsync(plant, ct);
    }

    // Replacing a plant ends the old one on the new one's planting date, so the date keys tie (SPEC §10.8). An ended plant
    // is never modified again, so its rowversion marks when it ended; rowversion values never repeat, so the order is total.
    private static IOrderedQueryable<Plant> OrderNewestFirst(IQueryable<Plant> plants) =>
        plants
            .OrderByDescending(p => p.LifecycleStatus == PlantLifecycleStatus.Active)
            .ThenByDescending(p => p.StatusEffectiveDate)
            .ThenByDescending(p => p.PlantingDate)
            .ThenByDescending(p => p.RowVersion);

    // Read-side (IPlantQueries)
    public async Task<IReadOnlyList<PlantOpenTaskDto>> GetUnconfirmedOpenTasksTargetingPlantAsync(
        Guid plantId,
        IReadOnlyList<Guid> confirmedTaskIds,
        CancellationToken ct = default)
    {
        return await context.CareTasks
            .AsNoTracking()
            .Where(t => t.Status == CareTaskStatus.Scheduled
                || t.Status == CareTaskStatus.InProgress
                || t.Status == CareTaskStatus.Completed)
            .Where(t => t.TargetPlantId == plantId || t.TargetPlants.Any(tp => tp.PlantId == plantId))
            // Filter before Take so tasks beyond the first page can still be confirmed in later rounds.
            .Where(t => !confirmedTaskIds.Contains(t.Id))
            .OrderBy(t => t.ExecutionDate)
            .ThenBy(t => t.Id)
            .Take(_maxOpenTasks)
            .Select(t => new PlantOpenTaskDto(t.Id, t.TaskType, t.TargetScope, t.Status, t.ExecutionDate))
            .ToListAsync(ct);
    }

    public async Task<MasterDataStatus?> GetVarietyStatusAsync(Guid varietyId, CancellationToken ct = default)
    {
        return await context.Varieties
            .AsNoTracking()
            .Where(v => v.Id == varietyId)
            .Select(v => (MasterDataStatus?)v.Status)
            .FirstOrDefaultAsync(ct);
    }
}
