using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using System.Security.Cryptography;
using System.Text;

namespace HQSCare.Application.UnitTests.Common;

public sealed class FakePlantRepository : IPlantRepository
{
    public List<Plant> Plants { get; } = [];

    // Entities built in memory have an empty RowVersion, so list position stands in for the database rowversion key.
    private IEnumerable<Plant> NewestFirst(Guid plantPositionId) =>
        Plants
            .Select((plant, index) => (plant, index))
            .Where(x => x.plant.PlantPositionId == plantPositionId)
            .OrderByDescending(x => x.plant.LifecycleStatus == PlantLifecycleStatus.Active)
            .ThenByDescending(x => x.plant.StatusEffectiveDate)
            .ThenByDescending(x => x.plant.PlantingDate)
            .ThenByDescending(x => x.index)
            .Select(x => x.plant);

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
        IReadOnlyList<Plant> history = NewestFirst(plantPositionId).ToList();
        return Task.FromResult(history);
    }

    public Task<Plant?> GetLatestByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default)
    {
        return Task.FromResult(NewestFirst(plantPositionId).FirstOrDefault());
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
    public Dictionary<Guid, MasterDataStatus> VarietyStatuses { get; } = [];

    public int CallCount { get; private set; }
    public IReadOnlyList<Guid>? LastConfirmedTaskIds { get; private set; }

    public Task<PlantOpenTasksSnapshotDto> GetOpenTasksSnapshotAsync(Guid plantId, CancellationToken ct = default)
    {
        CallCount++;
        List<PlantOpenTaskDto> tasks = OpenTasksByPlantId.TryGetValue(plantId, out var list) ? list : [];
        var version = tasks.Count == 0
            ? null
            : Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(string.Join(",", tasks.Select(t => t.Id).Order()))));
        return Task.FromResult(new PlantOpenTasksSnapshotDto(tasks.Count, version, tasks.Take(100).ToList()));
    }

    public Task<IReadOnlyList<PlantOpenTaskDto>> GetUnconfirmedOpenTasksTargetingPlantAsync(
        Guid plantId,
        IReadOnlyList<Guid> confirmedTaskIds,
        CancellationToken ct = default)
    {
        CallCount++;
        LastConfirmedTaskIds = confirmedTaskIds;
        IReadOnlyList<PlantOpenTaskDto> tasks = OpenTasksByPlantId.TryGetValue(plantId, out var list)
            ? list.Where(t => !confirmedTaskIds.Contains(t.Id)).ToList()
            : [];
        return Task.FromResult(tasks);
    }

    public Task<MasterDataStatus?> GetVarietyStatusAsync(Guid varietyId, CancellationToken ct = default)
    {
        MasterDataStatus? status = VarietyStatuses.TryGetValue(varietyId, out var value) ? value : null;
        return Task.FromResult(status);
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
