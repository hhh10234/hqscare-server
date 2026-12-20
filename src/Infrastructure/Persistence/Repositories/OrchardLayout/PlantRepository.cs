using System.Globalization;
using System.Linq.Expressions;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Repositories;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using HQSCare.Application.Features.OrchardMap.Common;
using HQSCare.Application.Features.Plants.Common;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class PlantRepository(ApplicationDbContext context) : IPlantRepository, IPlantQueries
{
    private const int _maxOpenTasks = 100;
    private const int _maxHistoryItems = 50;

    private static readonly Expression<Func<PlantPosition, PositionLocationRow>> _toLocationRow = pp => new PositionLocationRow(
        pp.Id,
        pp.PositionCode,
        pp.PlantingRowId,
        pp.PlantingRow!.RowName,
        pp.PlantingRow.ZoneId,
        pp.PlantingRow.Zone!.ZoneName,
        pp.Coordinates,
        pp.IsDeleted);

    // Write-side (IPlantRepository)
    public async Task<Plant?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await context.Plants
            .Include(p => p.Variety)
            .Include(p => p.PlantPosition)
            .FirstOrDefaultAsync(p => p.Id == id, ct);
    }

    public async Task<IReadOnlyList<Plant>> GetByIdsWithHierarchyAsync(IEnumerable<Guid> ids, CancellationToken ct = default)
    {
        var idList = ids.Distinct().ToList();
        if (idList.Count == 0)
        {
            return [];
        }

        return await context.Plants
            .Include(p => p.PlantPosition)
                .ThenInclude(pp => pp!.PlantingRow)
                    .ThenInclude(pr => pr!.Zone)
            .Where(p => idList.Contains(p.Id))
            .ToListAsync(ct);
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

    public async Task<bool> HasActivePlantsOnRowAsync(Guid rowId, CancellationToken ct = default)
    {
        return await context.Plants
            .AnyAsync(p => p.LifecycleStatus == PlantLifecycleStatus.Active
                && context.PlantPositions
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

    public void SetOriginalRowVersion(Plant plant, byte[] rowVersion) =>
        context.Entry(plant).Property(p => p.RowVersion).OriginalValue = rowVersion;

    // Replacing a plant ends the old one on the new one's planting date, so the date keys tie (SPEC §10.8). An ended plant
    // is never modified again, so its rowversion marks when it ended; rowversion values never repeat, so the order is total.
    private static IOrderedQueryable<Plant> OrderNewestFirst(IQueryable<Plant> plants) =>
        plants
            .OrderByDescending(p => p.LifecycleStatus == PlantLifecycleStatus.Active)
            .ThenByDescending(p => p.StatusEffectiveDate)
            .ThenByDescending(p => p.PlantingDate)
            .ThenByDescending(p => p.RowVersion);

    // Read-side (IPlantQueries)
    private IQueryable<CareTask> TasksTargeting(Guid plantId) =>
        context.CareTasks
            .AsNoTracking()
            .Where(t => t.TargetPlantId == plantId || t.TargetPlants.Any(tp => tp.PlantId == plantId));

    private IQueryable<CareTask> OpenTasksTargeting(Guid plantId) =>
        TasksTargeting(plantId)
            .Where(t => t.Status == CareTaskStatus.Scheduled
                || t.Status == CareTaskStatus.InProgress
                || t.Status == CareTaskStatus.Completed);

    public async Task<PlantOpenTasksSnapshotResponse> GetOpenTasksSnapshotAsync(Guid plantId, CancellationToken ct = default)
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
            return new PlantOpenTasksSnapshotResponse(0, null, []);
        }

        var tasks = await OpenTasksTargeting(plantId)
            .OrderBy(t => t.ExecutionDate)
            .ThenBy(t => t.Id)
            .Take(_maxOpenTasks)
            .Select(t => new PlantOpenTaskResponse(t.Id, t.TaskType, t.TargetScope!.Value, t.Status, t.ExecutionDate!.Value))
            .ToListAsync(ct);

        return new PlantOpenTasksSnapshotResponse(row.OpenTaskCount, row.Version, tasks);
    }

    public async Task<MasterDataStatus?> GetVarietyStatusAsync(Guid varietyId, CancellationToken ct = default)
    {
        return await context.Varieties
            .AsNoTracking()
            .Where(v => v.Id == varietyId)
            .Select(v => (MasterDataStatus?)v.Status)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<PlantDetailResponse?> GetDetailAsync(Guid ownerId, Guid plantId, CancellationToken ct = default)
    {
        // Ownership is part of the query: a plant of another owner's orchard reads exactly like a missing one (404, GBR-04).
        var plant = await context.Plants
            .AsNoTracking()
            .Where(p => p.Id == plantId && p.PlantPosition!.PlantingRow!.Zone!.MemberOrchard!.OwnerId == ownerId)
            .Select(p => new
            {
                p.Id,
                p.RowVersion,
                p.PlantPositionId,
                p.VarietyId,
                VarietyName = p.Variety!.Name,
                p.PlantingDate,
                p.LifecycleStatus,
                p.StatusEffectiveDate,
                p.StatusReason,
                p.Notes,
                p.ReplacesPlantId
            })
            .FirstOrDefaultAsync(ct);

        if (plant is null)
        {
            return null;
        }

        var location = await context.PlantPositions
            .AsNoTracking()
            .Where(pp => pp.Id == plant.PlantPositionId)
            .Select(_toLocationRow)
            .SingleAsync(ct);
        var (positionHistory, positionHistoryCount) = await GetPositionPlantsAsync(plant.PlantPositionId, ct);
        var linkedHistory = await GetLinkedHistoryAsync(plant.Id, ct);

        return new PlantDetailResponse(
            plant.Id,
            plant.RowVersion,
            ToLocationDto(location),
            plant.VarietyId,
            plant.VarietyName,
            plant.PlantingDate,
            plant.LifecycleStatus,
            plant.LifecycleStatus != PlantLifecycleStatus.Active,
            plant.StatusEffectiveDate,
            plant.StatusReason,
            plant.Notes,
            plant.ReplacesPlantId,
            PlantStatusHistory.Build(plant.LifecycleStatus, plant.PlantingDate, plant.StatusEffectiveDate, plant.StatusReason),
            positionHistory,
            positionHistoryCount,
            linkedHistory);
    }

    public async Task<PlantPositionHistoryResponse?> GetPositionHistoryAsync(Guid ownerId, Guid positionId, CancellationToken ct = default)
    {
        var location = await context.PlantPositions
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(pp => pp.Id == positionId && pp.PlantingRow!.Zone!.MemberOrchard!.OwnerId == ownerId)
            .Select(_toLocationRow)
            .FirstOrDefaultAsync(ct);

        if (location is null)
        {
            return null;
        }

        var (plants, plantCount) = await GetPositionPlantsAsync(location.PositionId, ct);
        return new PlantPositionHistoryResponse(ToLocationDto(location), plants, plantCount, location.IsDeleted);
    }

    private static PlantLocationResponse ToLocationDto(PositionLocationRow row) => new(
        row.PositionId,
        row.PositionCode,
        row.RowId,
        row.RowName,
        row.ZoneId,
        row.ZoneName,
        GeoJsonGeometryMapper.ToGeoJson(row.Coordinates));

    private async Task<(IReadOnlyList<PlantPositionHistoryItemResponse> Plants, int Count)> GetPositionPlantsAsync(
        Guid positionId,
        CancellationToken ct)
    {
        var plantsAtPosition = context.Plants.AsNoTracking().Where(p => p.PlantPositionId == positionId);

        var plants = await OrderNewestFirst(plantsAtPosition)
            .Take(_maxHistoryItems)
            .Select(p => new PlantPositionHistoryItemResponse(
                p.Id,
                p.VarietyId,
                p.Variety!.Name,
                p.PlantingDate,
                p.LifecycleStatus,
                p.StatusEffectiveDate,
                p.StatusReason,
                p.ReplacesPlantId))
            .ToListAsync(ct);
        var count = await plantsAtPosition.CountAsync(ct);

        return (plants, count);
    }

    // Only records aimed at this plant itself count; Row/Zone-level records are not its own history (SPEC §14).
    private async Task<PlantLinkedHistoryResponse> GetLinkedHistoryAsync(Guid plantId, CancellationToken ct)
    {
        var routineTasks = TasksTargeting(plantId).Where(t => t.TaskType == CareTaskType.RoutineCare);
        var correctiveTasks = TasksTargeting(plantId).Where(t => t.TaskType == CareTaskType.Corrective);
        var inspections = context.InspectionResults.AsNoTracking().Where(i => i.TargetPlantId == plantId);
        var findings = context.Findings.AsNoTracking().Where(f => f.AffectedPlantId == plantId);

        var careTaskItems = await NewestTasks(routineTasks).ToListAsync(ct);
        var careTaskCount = await routineTasks.CountAsync(ct);
        var correctiveTaskItems = await NewestTasks(correctiveTasks).ToListAsync(ct);
        var correctiveTaskCount = await correctiveTasks.CountAsync(ct);

        var inspectionItems = await inspections
            .OrderByDescending(i => i.InspectionDate)
            .ThenByDescending(i => i.Id)
            .Take(_maxHistoryItems)
            .Select(i => new PlantInspectionHistoryItemResponse(i.Id, i.InspectionDate, i.Result, i.Notes))
            .ToListAsync(ct);
        var inspectionCount = await inspections.CountAsync(ct);

        var findingItems = await findings
            .OrderByDescending(f => f.RecordedDate)
            .ThenByDescending(f => f.Id)
            .Take(_maxHistoryItems)
            .Select(f => new PlantFindingHistoryItemResponse(f.Id, f.RecordedDate, f.Status, f.Description, f.ResolvedDate, f.InspectionResultId))
            .ToListAsync(ct);
        var findingCount = await findings.CountAsync(ct);

        // HarvestRecord is linked to a Zone and a crop season only, so no harvest can be attributed to one plant (SPEC §14).
        return new PlantLinkedHistoryResponse(
            careTaskItems,
            careTaskCount,
            correctiveTaskItems,
            correctiveTaskCount,
            inspectionItems,
            inspectionCount,
            findingItems,
            findingCount,
            HarvestHistoryAvailable: false);
    }

    private static IQueryable<PlantTaskHistoryItemResponse> NewestTasks(IQueryable<CareTask> tasks) =>
        tasks
            .OrderByDescending(t => t.ExecutionDate)
            .ThenByDescending(t => t.Id)
            .Take(_maxHistoryItems)
            .Select(t => new PlantTaskHistoryItemResponse(
                t.Id,
                t.TaskType,
                t.TargetScope!.Value,
                t.Status,
                t.ExecutionDate!.Value,
                t.CompletedAt,
                t.VerifiedAt,
                t.ExpectedCare != null ? t.ExpectedCare.CareAction!.CareType : null,
                t.FindingId));

    private sealed record PositionLocationRow(
        Guid PositionId,
        int PositionCode,
        Guid RowId,
        string RowName,
        Guid ZoneId,
        string ZoneName,
        Point Coordinates,
        bool IsDeleted);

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

    public async Task<IReadOnlyList<RowCandidatePositionsProjectionResponse>> GetRowCandidatePositionsProjectionAsync(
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
            .Select(x => new RowCandidatePositionsProjectionResponse(x.Id, x.PositionCode.ToString(CultureInfo.InvariantCulture), x.HasAnyHistory))
            .ToList();
    }

    public async Task<IReadOnlyList<PlantPositionSummaryResponse>> GetPositionsInOrchardAsync(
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
            .Select(x => new PlantPositionSummaryResponse(x.Id, x.PlantingRowId, x.PositionCode.ToString(CultureInfo.InvariantCulture)))
            .ToList();
    }

    public async Task<IReadOnlyList<PositionPlantClassificationResponse>> GetPositionClassificationAsync(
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
            .Select(x => new PositionPlantClassificationResponse(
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
