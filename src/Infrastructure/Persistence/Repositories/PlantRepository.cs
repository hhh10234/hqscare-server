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
        return await context.Plants
            .Where(p => p.PlantPositionId == plantPositionId)
            .OrderByDescending(p => p.StatusEffectiveDate)
            .ToListAsync(ct);
    }

    public async Task AddAsync(Plant plant, CancellationToken ct = default)
    {
        await context.Plants.AddAsync(plant, ct);
    }

    // Read-side (IPlantQueries)
    public async Task<IReadOnlyList<PlantOpenTaskDto>> GetOpenTasksTargetingPlantAsync(Guid plantId, CancellationToken ct = default)
    {
        return await context.CareTasks
            .AsNoTracking()
            .Where(t => t.Status == CareTaskStatus.Scheduled
                || t.Status == CareTaskStatus.InProgress
                || t.Status == CareTaskStatus.Completed)
            .Where(t => t.TargetPlantId == plantId || t.TargetPlants.Any(tp => tp.PlantId == plantId))
            .OrderBy(t => t.ExecutionDate)
            .ThenBy(t => t.Id)
            .Take(_maxOpenTasks)
            .Select(t => new PlantOpenTaskDto(t.Id, t.TaskType, t.TargetScope, t.Status, t.ExecutionDate))
            .ToListAsync(ct);
    }
}
