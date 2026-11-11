using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.CareTasks;
using HQSCare.Application.Features.CareTasks.DTOs;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class CareTaskQueries(ApplicationDbContext context) : ICareTaskQueries
{
    public async Task<PaginatedList<CareTaskSummaryDto>> GetPagedAsync(
        Guid memberOrchardId,
        int pageNumber,
        int pageSize,
        CareTaskStatus? status,
        CareTaskType? taskType,
        Guid? zoneId,
        Guid? cropSeasonId,
        DateOnly? fromDate,
        DateOnly? toDate,
        bool isOverdueOnly,
        DateOnly todayInVietnam,
        CancellationToken ct = default)
    {
        var baseQuery = context.CareTasks
            .AsNoTracking()
            .Where(t => t.MemberOrchardId == memberOrchardId);

        if (status.HasValue)
        {
            baseQuery = baseQuery.Where(t => t.Status == status.Value);
        }

        if (taskType.HasValue)
        {
            baseQuery = baseQuery.Where(t => t.TaskType == taskType.Value);
        }

        if (zoneId.HasValue)
        {
            baseQuery = baseQuery.Where(t => t.TargetZoneId == zoneId.Value);
        }

        if (cropSeasonId.HasValue)
        {
            baseQuery = baseQuery.Where(t => t.CropSeasonId == cropSeasonId.Value);
        }

        if (fromDate.HasValue)
        {
            baseQuery = baseQuery.Where(t => t.ExecutionDate >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            baseQuery = baseQuery.Where(t => t.ExecutionDate <= toDate.Value);
        }

        if (isOverdueOnly)
        {
            baseQuery = baseQuery.Where(t => t.ExecutionDate < todayInVietnam &&
                (t.Status == CareTaskStatus.Scheduled || t.Status == CareTaskStatus.InProgress));
        }

        var totalCount = await baseQuery.CountAsync(ct);

        var items = await baseQuery
            .OrderBy(t => t.ExecutionDate)
            .ThenBy(t => t.Id)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(t => new CareTaskSummaryDto
            {
                Id = t.Id,
                TaskType = t.TaskType,
                Status = t.Status,
                TargetScope = t.TargetScope,
                TargetDescription = t.TargetScope == CareTaskTargetScope.Zone
                    ? (t.TargetZone != null ? t.TargetZone.ZoneName : "Zone")
                    : t.TargetScope == CareTaskTargetScope.Row
                        ? (t.TargetRow != null ? t.TargetRow.RowName : "Row")
                        : t.TargetScope == CareTaskTargetScope.Plant
                            ? (t.TargetPlant != null ? "Plant " + t.TargetPlantId : "Plant")
                            : "Specific Plants",
                ExecutionDate = t.ExecutionDate,
                ExecutionMethod = t.ExecutionMethod,
                IsOverdue = t.ExecutionDate < todayInVietnam &&
                    (t.Status == CareTaskStatus.Scheduled || t.Status == CareTaskStatus.InProgress),
                CropSeasonName = t.CropSeason != null ? t.CropSeason.SeasonName : null,
                CropSeasonStageName = t.CropSeasonStage != null ? t.CropSeasonStage.StageName : null,
                PlannedResourceCount = t.Resources.Count,
                RowVersion = Convert.ToBase64String(t.RowVersion)
            })
            .ToListAsync(ct);

        return new PaginatedList<CareTaskSummaryDto>(items, totalCount, pageNumber, pageSize);
    }

    public async Task<CareTaskDetailDto?> GetByIdAsync(
        Guid id,
        Guid ownerId,
        DateOnly todayInVietnam,
        CancellationToken ct = default)
    {
        return await context.CareTasks
            .AsNoTracking()
            .Where(t => t.Id == id && t.MemberOrchard != null && t.MemberOrchard.OwnerId == ownerId)
            .Select(t => new CareTaskDetailDto
            {
                Id = t.Id,
                MemberOrchardId = t.MemberOrchardId,
                TaskType = t.TaskType,
                Status = t.Status,
                TargetScope = t.TargetScope,
                TargetZoneId = t.TargetZoneId,
                TargetRowId = t.TargetRowId,
                TargetPlantId = t.TargetPlantId,
                SpecificPlantIds = t.TargetPlants.Select(p => p.PlantId).ToList(),
                ExecutionDate = t.ExecutionDate,
                ExecutionMethod = t.ExecutionMethod,
                WorkInstructions = t.WorkInstructions,
                Notes = t.Notes,
                CropSeasonId = t.CropSeasonId,
                CropSeasonStageId = t.CropSeasonStageId,
                ExpectedCareId = t.ExpectedCareId,
                FindingId = t.FindingId,
                ChosenTreatment = t.ChosenTreatment,
                CycleIntervalDays = t.CycleIntervalDays,
                IsOverdue = t.ExecutionDate < todayInVietnam &&
                    (t.Status == CareTaskStatus.Scheduled || t.Status == CareTaskStatus.InProgress),
                Resources = t.Resources.Select(r => new ResourceDto
                {
                    InventoryItemId = r.InventoryItemId,
                    InventoryItemName = r.InventoryItem != null ? r.InventoryItem.ItemName : string.Empty,
                    ItemType = r.InventoryItem != null ? r.InventoryItem.ItemType : InventoryItemType.ConsumableMaterial,
                    UnitName = r.InventoryItem != null && r.InventoryItem.StockUnit != null ? r.InventoryItem.StockUnit.Name : string.Empty,
                    PlannedQuantity = r.PlannedQuantity,
                    ReservedQuantity = r.ReservedQuantity,
                    IsShortage = r.InventoryItem != null && (
                        r.InventoryItem.ItemType == InventoryItemType.ReusableTool
                            ? r.PlannedQuantity > r.ReservedQuantity
                            : (r.InventoryItem.ReservedQuantity - r.InventoryItem.OnHandQuantity) > 0m),
                    ShortageQuantity = r.InventoryItem != null
                        ? (r.InventoryItem.ItemType == InventoryItemType.ReusableTool
                            ? (r.PlannedQuantity > r.ReservedQuantity ? r.PlannedQuantity - r.ReservedQuantity : 0m)
                            : ((r.InventoryItem.ReservedQuantity - r.InventoryItem.OnHandQuantity) > 0m ? r.InventoryItem.ReservedQuantity - r.InventoryItem.OnHandQuantity : 0m))
                        : 0m
                }).ToList(),
                RowVersion = Convert.ToBase64String(t.RowVersion)
            })
            .FirstOrDefaultAsync(ct);
    }

    public async Task<TaskLaborCostDto?> GetLaborCostAsync(Guid orchardId, Guid taskId, CancellationToken ct = default)
    {
        return await context.CareTasks
            .AsNoTracking()
            .Where(t => t.Id == taskId && t.MemberOrchardId == orchardId)
            .Select(t => new TaskLaborCostDto(
                t.Id,
                t.TaskType,
                t.Status,
                t.ExecutionMethod,
                t.ExecutionDate,
                t.StartedAt,
                t.CompletedAt,
                t.VerifiedAt,
                t.AssignedWorkers
                    .OrderBy(w => w.JoinedAt)
                    .ThenBy(w => w.WorkerId)
                    .Select(w => new TaskLaborCostWorkerDto(w.WorkerId, w.Worker!.Name, w.JoinedAt, w.CompletedAt))
                    .ToList(),
                t.TotalLaborCost,
                t.LaborCostNote,
                t.RowVersion))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<PaginatedList<ExecutedCareTaskDto>> GetExecutedPagedAsync(
        Guid orchardId,
        CareTaskStatus? status,
        bool? laborCostRecorded,
        DateOnly? fromDate,
        DateOnly? toDate,
        int pageNumber,
        int pageSize,
        CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(pageNumber, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(pageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(pageSize, 100);
        var offset = ((long)pageNumber - 1) * pageSize;
        if (offset > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(pageNumber), "Page offset exceeds the supported range.");
        }

        var query = context.CareTasks
            .AsNoTracking()
            .Where(t => t.MemberOrchardId == orchardId
                        && (t.Status == CareTaskStatus.Completed || t.Status == CareTaskStatus.Verified));

        if (status.HasValue)
        {
            query = query.Where(t => t.Status == status.Value);
        }

        if (laborCostRecorded == true)
        {
            query = query.Where(t => t.TotalLaborCost != null);
        }
        else if (laborCostRecorded == false)
        {
            query = query.Where(t => t.TotalLaborCost == null);
        }

        if (fromDate.HasValue)
        {
            query = query.Where(t => t.ExecutionDate >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            query = query.Where(t => t.ExecutionDate <= toDate.Value);
        }

        var count = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(t => t.CompletedAt)
            .ThenByDescending(t => t.Id)
            .Skip((int)offset)
            .Take(pageSize)
            .Select(t => new ExecutedCareTaskDto(
                t.Id,
                t.TaskType,
                t.Status,
                t.ExecutionMethod,
                t.TargetScope,
                t.ExecutionDate,
                t.CompletedAt,
                t.VerifiedAt,
                t.CropSeasonId,
                t.CropSeason != null ? t.CropSeason.SeasonName : null,
                t.TargetZone != null ? t.TargetZone.Id
                    : t.TargetRow != null ? t.TargetRow.ZoneId
                    : t.TargetPlant!.PlantPosition!.PlantingRow!.ZoneId,
                t.TargetZone != null ? t.TargetZone.ZoneCode
                    : t.TargetRow != null ? t.TargetRow.Zone!.ZoneCode
                    : t.TargetPlant!.PlantPosition!.PlantingRow!.Zone!.ZoneCode,
                t.TargetZone != null ? t.TargetZone.ZoneName
                    : t.TargetRow != null ? t.TargetRow.Zone!.ZoneName
                    : t.TargetPlant!.PlantPosition!.PlantingRow!.Zone!.ZoneName,
                t.TargetRow != null ? t.TargetRow.Id
                    : t.TargetPlant != null ? t.TargetPlant.PlantPosition!.PlantingRowId : (Guid?)null,
                t.TargetRow != null ? t.TargetRow.RowCode
                    : t.TargetPlant != null ? t.TargetPlant.PlantPosition!.PlantingRow!.RowCode : null,
                t.TargetRow != null ? t.TargetRow.RowName
                    : t.TargetPlant != null ? t.TargetPlant.PlantPosition!.PlantingRow!.RowName : null,
                t.TargetPlantId,
                t.TargetPlant != null ? t.TargetPlant.PlantPosition!.PositionCode : (int?)null,
                t.TargetScope == CareTaskTargetScope.SpecificPlants ? t.TargetPlants.Count() : (int?)null,
                t.AssignedWorkers.Count(),
                t.TotalLaborCost))
            .ToListAsync(ct);

        return new PaginatedList<ExecutedCareTaskDto>(items, count, pageNumber, pageSize);
    }
}
