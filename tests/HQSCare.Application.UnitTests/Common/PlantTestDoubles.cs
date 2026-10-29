using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.UnitTests.Common;

public sealed class FakePlantRepository : IPlantRepository
{
    public List<Plant> Plants { get; } = [];

    public Task<Plant?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return Task.FromResult(Plants.FirstOrDefault(p => p.Id == id));
    }

    public Task<Plant?> GetActiveByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default)
    {
        return Task.FromResult(Plants.FirstOrDefault(p => p.PlantPositionId == plantPositionId && !p.IsTerminal));
    }

    public Task<IReadOnlyList<Plant>> GetHistoryByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default)
    {
        IReadOnlyList<Plant> history = Plants.Where(p => p.PlantPositionId == plantPositionId).ToList();
        return Task.FromResult(history);
    }

    public Task AddAsync(Plant plant, CancellationToken ct = default)
    {
        Plants.Add(plant);
        return Task.CompletedTask;
    }
}

public sealed class FakePlantQueries : IPlantQueries
{
    public Dictionary<Guid, List<PlantOpenTaskDto>> OpenTasksByPlantId { get; } = [];

    public int CallCount { get; private set; }

    public Task<IReadOnlyList<PlantOpenTaskDto>> GetOpenTasksTargetingPlantAsync(Guid plantId, CancellationToken ct = default)
    {
        CallCount++;
        IReadOnlyList<PlantOpenTaskDto> tasks = OpenTasksByPlantId.TryGetValue(plantId, out var list) ? list : [];
        return Task.FromResult(tasks);
    }
}

public sealed class FakeChangeHistoryRepository : IChangeHistoryRepository
{
    public List<ChangeHistory> Entries { get; } = [];

    public Task AddAsync(ChangeHistory changeHistory, CancellationToken ct = default)
    {
        Entries.Add(changeHistory);
        return Task.CompletedTask;
    }
}
