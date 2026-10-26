using HQSCare.Application.Features.CareTasks;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Repositories;

namespace HQSCare.Application.UnitTests.Features.Plants;

public sealed class FakePlantRepository : IPlantRepository
{
    private readonly Dictionary<Guid, (Plant Plant, Guid OwnerId)> _plants = [];

    public void AddOwned(Plant plant, Guid ownerId) => _plants[plant.Id] = (plant, ownerId);

    public Task<Plant?> GetByIdAsync(Guid id, CancellationToken ct = default) =>
        Task.FromResult(_plants.TryGetValue(id, out var entry) ? entry.Plant : null);

    public Task<Plant?> GetOwnedByIdAsync(Guid id, Guid ownerId, CancellationToken ct = default) =>
        Task.FromResult(_plants.TryGetValue(id, out var entry) && entry.OwnerId == ownerId ? entry.Plant : null);

    public Task<Plant?> GetActiveByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<Plant>> GetHistoryByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task AddAsync(Plant plant, CancellationToken ct = default) => throw new NotSupportedException();
}

public sealed class FakeCareTaskQueries : ICareTaskQueries
{
    public List<OpenTaskDto> OpenTasks { get; } = [];

    public Task<IReadOnlyList<OpenTaskDto>> GetOpenTasksForPlantAsync(Guid plantId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<OpenTaskDto>>(OpenTasks.ToList());
}

public sealed class FakeChangeHistoryRepository : IChangeHistoryRepository
{
    public List<ChangeHistory> Added { get; } = [];

    public Task AddAsync(ChangeHistory changeHistory, CancellationToken ct = default)
    {
        Added.Add(changeHistory);
        return Task.CompletedTask;
    }
}
