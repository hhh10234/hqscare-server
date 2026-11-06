using System.Globalization;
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

    public async Task<bool> HasPlantsOnRowAsync(Guid rowId, CancellationToken ct = default)
    {
        return await context.Plants
            .AnyAsync(p => context.PlantPositions
                .Where(pos => pos.PlantingRowId == rowId)
                .Select(pos => pos.Id)
                .Contains(p.PlantPositionId), ct);
    }

    public async Task<bool> HasAnyPlantByPositionIdAsync(Guid plantPositionId, CancellationToken ct = default)
    {
        return await context.Plants
            .AnyAsync(p => p.PlantPositionId == plantPositionId, ct);
    }

    public async Task<HashSet<Guid>> GetPositionIdsWithPlantsByRowIdAsync(Guid rowId, CancellationToken ct = default)
    {
        var ids = await context.Plants
            .Where(p => context.PlantPositions
                .Where(pos => pos.PlantingRowId == rowId)
                .Select(pos => pos.Id)
                .Contains(p.PlantPositionId))
            .Select(p => p.PlantPositionId)
            .Distinct()
            .ToListAsync(ct);

        return ids.ToHashSet();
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
    private IQueryable<CareTask> OpenTasksTargeting(Guid plantId) =>
        context.CareTasks
            .AsNoTracking()
            .Where(t => t.Status == CareTaskStatus.Scheduled
                || t.Status == CareTaskStatus.InProgress
                || t.Status == CareTaskStatus.Completed)
            .Where(t => t.TargetPlantId == plantId || t.TargetPlants.Any(tp => tp.PlantId == plantId));

    public async Task<PlantOpenTasksSnapshotDto> GetOpenTasksSnapshotAsync(Guid plantId, CancellationToken ct = default)
    {
        // The version hashes every open task id in the database, so it changes whenever a task is created or closed, however many
        // tasks there are. EF Core cannot translate STRING_AGG/HASHBYTES; varchar(max) keeps STRING_AGG past its 8,000-byte limit.
        var rows = await context.Database.SqlQuery<OpenTaskSetVersionRow>($"""
            SELECT COUNT(*) AS OpenTaskCount,
                   CONVERT(varchar(64), HASHBYTES('SHA2_256',
                       STRING_AGG(CONVERT(varchar(max), t.Id), ',') WITHIN GROUP (ORDER BY t.Id)), 2) AS Version
            FROM CareTasks AS t
            WHERE t.Status IN ('Scheduled', 'InProgress', 'Completed')
              AND (t.TargetPlantId = {plantId}
                   OR EXISTS (SELECT 1 FROM CareTaskPlants AS tp WHERE tp.CareTaskId = t.Id AND tp.PlantId = {plantId}))
            """).ToListAsync(ct);
        var row = rows.Single();

        if (row.OpenTaskCount == 0)
        {
            return new PlantOpenTasksSnapshotDto(0, null, []);
        }

        var tasks = await OpenTasksTargeting(plantId)
            .OrderBy(t => t.ExecutionDate)
            .ThenBy(t => t.Id)
            .Take(_maxOpenTasks)
            .Select(t => new PlantOpenTaskDto(t.Id, t.TaskType, t.TargetScope, t.Status, t.ExecutionDate))
            .ToListAsync(ct);

        return new PlantOpenTasksSnapshotDto(row.OpenTaskCount, row.Version, tasks);
    }

    public async Task<MasterDataStatus?> GetVarietyStatusAsync(Guid varietyId, CancellationToken ct = default)
    {
        return await context.Varieties
            .AsNoTracking()
            .Where(v => v.Id == varietyId)
            .Select(v => (MasterDataStatus?)v.Status)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<long> GetCandidatePositionCountByRowIdAsync(
        Guid orchardId, Guid zoneId, Guid rowId, CancellationToken ct = default)
    {
        return await context.PlantPositions
            .AsNoTracking()
            .Where(pos => pos.PlantingRowId == rowId
                && pos.PlantingRow!.ZoneId == zoneId
                && pos.PlantingRow.Zone!.MemberOrchardId == orchardId
                && !context.Plants.Any(p => p.PlantPositionId == pos.Id && p.LifecycleStatus == PlantLifecycleStatus.Active))
            .LongCountAsync(ct);
    }

    public async Task<long> GetTotalPositionCountByRowIdAsync(
        Guid orchardId, Guid zoneId, Guid rowId, CancellationToken ct = default)
    {
        return await context.PlantPositions
            .AsNoTracking()
            .Where(pos => pos.PlantingRowId == rowId
                && pos.PlantingRow!.ZoneId == zoneId
                && pos.PlantingRow.Zone!.MemberOrchardId == orchardId)
            .LongCountAsync(ct);
    }

    public async Task<IReadOnlyList<RowCandidatePositionsProjectionDto>> GetRowCandidatePositionsProjectionAsync(
        Guid orchardId, Guid zoneId, Guid rowId, int limit = 501, CancellationToken ct = default)
    {
        var raw = await context.PlantPositions
            .AsNoTracking()
            .Where(pos => pos.PlantingRowId == rowId
                && pos.PlantingRow!.ZoneId == zoneId
                && pos.PlantingRow.Zone!.MemberOrchardId == orchardId
                && !context.Plants.Any(p => p.PlantPositionId == pos.Id && p.LifecycleStatus == PlantLifecycleStatus.Active))
            .OrderBy(pos => pos.PositionCode)
            .ThenBy(pos => pos.Id)
            .Take(limit)
            .Select(pos => new
            {
                pos.Id,
                pos.PositionCode,
                HasAnyHistory = context.Plants.Any(p => p.PlantPositionId == pos.Id),
            })
            .ToListAsync(ct);

        return raw
            .Select(x => new RowCandidatePositionsProjectionDto(x.Id, x.PositionCode.ToString(CultureInfo.InvariantCulture), x.HasAnyHistory))
            .ToList();
    }

    public async Task<IReadOnlyList<PlantPositionSummaryDto>> GetPositionsInOrchardAsync(
        Guid orchardId, IReadOnlyList<Guid> positionIds, CancellationToken ct = default)
    {
        if (positionIds.Count == 0)
        {
            return [];
        }

        var raw = await context.PlantPositions
            .AsNoTracking()
            .Where(pos => positionIds.Contains(pos.Id)
                && pos.PlantingRow!.Zone!.MemberOrchardId == orchardId)
            .Select(pos => new
            {
                pos.Id,
                pos.PlantingRowId,
                pos.PositionCode,
            })
            .ToListAsync(ct);

        return raw
            .Select(x => new PlantPositionSummaryDto(x.Id, x.PlantingRowId, x.PositionCode.ToString(CultureInfo.InvariantCulture)))
            .ToList();
    }

    public async Task<IReadOnlyList<PositionPlantClassificationDto>> GetPositionClassificationAsync(
        Guid orchardId, IReadOnlyList<Guid> positionIds, CancellationToken ct = default)
    {
        if (positionIds.Count == 0)
        {
            return [];
        }

        var raw = await context.PlantPositions
            .AsNoTracking()
            .Where(pos => positionIds.Contains(pos.Id)
                && pos.PlantingRow!.Zone!.MemberOrchardId == orchardId)
            .Select(pos => new
            {
                pos.Id,
                pos.PositionCode,
                ActivePlant = context.Plants
                    .Where(p => p.PlantPositionId == pos.Id && p.LifecycleStatus == PlantLifecycleStatus.Active)
                    .Select(p => new { p.Id, p.RowVersion })
                    .FirstOrDefault(),
                HasAnyHistory = context.Plants.Any(p => p.PlantPositionId == pos.Id),
            })
            .ToListAsync(ct);

        return raw
            .Select(x => new PositionPlantClassificationDto(
                PositionId: x.Id,
                PositionCode: x.PositionCode.ToString(CultureInfo.InvariantCulture),
                IsOccupied: x.ActivePlant != null,
                ActivePlantId: x.ActivePlant?.Id,
                ActivePlantRowVersion: x.ActivePlant?.RowVersion,
                HasAnyHistory: x.HasAnyHistory))
            .ToList();
    }

    private sealed class OpenTaskSetVersionRow
    {
        public int OpenTaskCount { get; init; }
        public string? Version { get; init; }
    }
}
