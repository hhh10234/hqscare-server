using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using System.Security.Cryptography;
using System.Text;

namespace HQSCare.Application.UnitTests.Common;

public sealed class FakePlantRepository : IPlantRepository
{
    public List<Plant> Plants { get; } = [];
    public List<(Plant Plant, byte[] RowVersion)> OriginalRowVersions { get; } = [];

    public void SetOriginalRowVersion(Plant plant, byte[] rowVersion)
    {
        OriginalRowVersions.Add((plant, rowVersion.ToArray()));
    }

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

    public Task<IReadOnlyList<Plant>> GetByIdsWithHierarchyAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var idSet = ids.ToHashSet();
        IReadOnlyList<Plant> result = Plants.Where(p => idSet.Contains(p.Id)).ToList();
        return Task.FromResult(result);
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

    public bool HasPlantsOnRowResponse { get; set; }
    public bool? HasActivePlantsOnRowResponse { get; set; }

    public Task<bool> HasPlantsOnRowAsync(Guid rowId, CancellationToken ct = default)
    {
        return Task.FromResult(HasPlantsOnRowResponse);
    }

    public Task<bool> HasActivePlantsOnRowAsync(Guid rowId, CancellationToken ct = default)
    {
        if (HasActivePlantsOnRowResponse.HasValue)
        {
            return Task.FromResult(HasActivePlantsOnRowResponse.Value);
        }

        if (HasPlantsOnRowResponse)
        {
            return Task.FromResult(true);
        }

        var hasActive = Plants.Any(p => p.LifecycleStatus == PlantLifecycleStatus.Active
            && p.PlantPosition != null
            && p.PlantPosition.PlantingRowId == rowId);
        return Task.FromResult(hasActive);
    }

    public Task<bool> HasAnyPlantByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default)
    {
        return Task.FromResult(Plants.Any(p => p.PlantPositionId == plantPositionId));
    }

    public HashSet<Guid> PositionIdsWithPlants { get; } = [];

    public Task<HashSet<Guid>> GetPositionIdsWithPlantsByRowIdAsync(Guid rowId, CancellationToken ct = default)
    {
        if (PositionIdsWithPlants.Count > 0)
        {
            return Task.FromResult(new HashSet<Guid>(PositionIdsWithPlants));
        }

        var ids = Plants
            .Where(p => p.PlantPosition != null && p.PlantPosition.PlantingRowId == rowId)
            .Select(p => p.PlantPositionId)
            .Distinct()
            .ToHashSet();
        return Task.FromResult(ids);
    }

    public Task AddAsync(Plant plant, CancellationToken ct = default)
    {
        Plants.Add(plant);
        return Task.CompletedTask;
    }
}

public sealed class FakePlantQueries : IPlantQueries
{
    public Dictionary<Guid, List<PlantOpenTaskResponse>> OpenTasksByPlantId { get; } = [];
    public Dictionary<Guid, MasterDataStatus> VarietyStatuses { get; } = [];
    public Dictionary<(Guid OwnerId, Guid PlantId), PlantDetailResponse> Details { get; } = [];
    public Dictionary<(Guid OwnerId, Guid PositionId), PlantPositionHistoryResponse> PositionHistories { get; } = [];

    public int CallCount { get; private set; }

    public Task<PlantOpenTasksSnapshotResponse> GetOpenTasksSnapshotAsync(Guid plantId, CancellationToken ct = default)
    {
        CallCount++;
        List<PlantOpenTaskResponse> tasks = OpenTasksByPlantId.TryGetValue(plantId, out var list) ? list : [];
        var version = tasks.Count == 0
            ? null
            : Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(string.Join(",", tasks.Select(t => t.Id).Order()))));
        return Task.FromResult(new PlantOpenTasksSnapshotResponse(tasks.Count, version, tasks.Take(100).ToList()));
    }

    public Task<MasterDataStatus?> GetVarietyStatusAsync(Guid varietyId, CancellationToken ct = default)
    {
        MasterDataStatus? status = VarietyStatuses.TryGetValue(varietyId, out var value) ? value : null;
        return Task.FromResult(status);
    }

    public Task<PlantDetailResponse?> GetDetailAsync(Guid ownerId, Guid plantId, CancellationToken ct = default)
    {
        return Task.FromResult(Details.GetValueOrDefault((ownerId, plantId)));
    }

    public Task<PlantPositionHistoryResponse?> GetPositionHistoryAsync(Guid ownerId, Guid positionId, CancellationToken ct = default)
    {
        return Task.FromResult(PositionHistories.GetValueOrDefault((ownerId, positionId)));
    }

    public long? CandidatePositionCountResponse { get; set; }
    public long? TotalPositionCountResponse { get; set; }
    public int TotalPositionsCount { get; set; }
    public List<RowCandidatePositionsProjectionResponse> RowCandidatePositions { get; } = [];
    public List<PlantPositionSummaryResponse> PositionsInOrchard { get; } = [];
    public List<PositionPlantClassificationResponse> PositionClassifications { get; } = [];

    public Task<long> GetCandidatePositionCountByRowIdAsync(Guid orchardId, Guid zoneId, Guid rowId, CancellationToken ct = default)
    {
        return Task.FromResult(CandidatePositionCountResponse ?? (long)RowCandidatePositions.Count);
    }

    public Task<long> GetTotalPositionCountByRowIdAsync(Guid orchardId, Guid zoneId, Guid rowId, CancellationToken ct = default)
    {
        return Task.FromResult(TotalPositionCountResponse ?? (long)TotalPositionsCount);
    }

    public Task<IReadOnlyList<RowCandidatePositionsProjectionResponse>> GetRowCandidatePositionsProjectionAsync(
        Guid orchardId, Guid zoneId, Guid rowId, int limit = 501, CancellationToken ct = default)
    {
        IReadOnlyList<RowCandidatePositionsProjectionResponse> result = RowCandidatePositions.Take(limit).ToList();
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<PlantPositionSummaryResponse>> GetPositionsInOrchardAsync(
        Guid orchardId, IReadOnlyList<Guid> positionIds, CancellationToken ct = default)
    {
        IReadOnlyList<PlantPositionSummaryResponse> result = PositionsInOrchard
            .Where(p => positionIds.Contains(p.Id))
            .ToList();
        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<PositionPlantClassificationResponse>> GetPositionClassificationAsync(
        Guid orchardId, IReadOnlyList<Guid> positionIds, CancellationToken ct = default)
    {
        IReadOnlyList<PositionPlantClassificationResponse> result = PositionClassifications
            .Where(p => positionIds.Contains(p.PositionId))
            .ToList();
        return Task.FromResult(result);
    }
}
