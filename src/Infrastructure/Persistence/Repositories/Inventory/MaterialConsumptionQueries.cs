using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.MaterialConsumption;
using HQSCare.Application.Features.MaterialConsumption.Contracts;
using HQSCare.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HQSCare.Infrastructure.Persistence.Repositories;

internal sealed class MaterialConsumptionQueries(ApplicationDbContext context) : IMaterialConsumptionQueries
{
    public Task<bool> CropSeasonBelongsToOrchardAsync(Guid orchardId, Guid cropSeasonId, CancellationToken ct = default)
        => context.CropSeasons.AsNoTracking().AnyAsync(s => s.Id == cropSeasonId && s.Zone!.MemberOrchardId == orchardId, ct);

    public Task<InventoryItemType?> GetInventoryItemTypeAsync(Guid orchardId, Guid inventoryItemId, CancellationToken ct = default)
        => context.InventoryItems.AsNoTracking()
            .Where(i => i.Id == inventoryItemId && i.MemberOrchardId == orchardId)
            .Select(i => (InventoryItemType?)i.ItemType)
            .FirstOrDefaultAsync(ct);

    public async Task<MaterialConsumptionReportResponse> GetReportAsync(
        Guid orchardId,
        Guid? cropSeasonId,
        Guid? zoneId,
        Guid? inventoryItemId,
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

        var lines = ConsumptionLines(orchardId, cropSeasonId, zoneId, inventoryItemId, fromDate, toDate);
        var itemCount = await lines.Select(x => x.ItemId).Distinct().CountAsync(ct);
        if (itemCount == 0)
        {
            return new MaterialConsumptionReportResponse(
                cropSeasonId, zoneId, inventoryItemId, fromDate, toDate, false, 0, 0, 0m, false,
                new PaginatedList<MaterialConsumptionRowResponse>([], 0, pageNumber, pageSize));
        }

        var totals = await lines
            .GroupBy(_ => 1)
            .Select(g => new
            {
                TaskCount = g.Select(x => x.TaskId).Distinct().Count(),
                KnownCost = g.Sum(x => x.KnownCost),
                UnknownQuantity = g.Sum(x => x.UnknownQuantity)
            })
            .SingleAsync(ct);

        var rows = await (from g in lines.GroupBy(x => x.ItemId).Select(g => new
        {
            ItemId = g.Key,
            Quantity = g.Sum(x => x.Quantity),
            // Each task and inventory item pair is unique in TaskResources.
            TaskCount = g.Count(),
            KnownCost = g.Sum(x => x.KnownCost),
            UnknownQuantity = g.Sum(x => x.UnknownQuantity)
        })
                          join i in context.InventoryItems.AsNoTracking() on g.ItemId equals i.Id
                          orderby i.ItemName, i.Id
                          select new MaterialConsumptionRowResponse(
                              i.Id, i.ItemName, i.Status, i.InputProductId, i.StockUnitId, i.StockUnit!.Code, i.StockUnit.Name,
                              g.Quantity, g.TaskCount, g.KnownCost, g.UnknownQuantity > 0m, g.UnknownQuantity))
            .Skip((int)offset)
            .Take(pageSize)
            .ToListAsync(ct);

        return new MaterialConsumptionReportResponse(
            cropSeasonId, zoneId, inventoryItemId, fromDate, toDate, true, itemCount, totals.TaskCount,
            totals.KnownCost, totals.UnknownQuantity > 0m,
            new PaginatedList<MaterialConsumptionRowResponse>(rows, itemCount, pageNumber, pageSize));
    }

    // Actual consumption comes only from TaskResources of Verified tasks (SPEC sections 19.3 and 20.3).
    // InventoryMovements are excluded because Consumption duplicates the event and Adjustment is not consumption (GBR-96/97).
    // The zone expression and Verified/positive-quantity rule mirror OperationalCostSummaryQueries; IT-UC077-14 checks consistency.
    private IQueryable<ConsumptionLine> ConsumptionLines(
        Guid orchardId,
        Guid? cropSeasonId,
        Guid? zoneId,
        Guid? inventoryItemId,
        DateOnly? fromDate,
        DateOnly? toDate)
    {
        var tasks = context.CareTasks.AsNoTracking()
            .Where(t => t.MemberOrchardId == orchardId && t.Status == CareTaskStatus.Verified);
        if (fromDate is { } from)
        {
            tasks = tasks.Where(t => t.ExecutionDate >= from);
        }

        if (toDate is { } to)
        {
            tasks = tasks.Where(t => t.ExecutionDate <= to);
        }

        if (cropSeasonId is { } seasonId)
        {
            tasks = tasks.Where(t => t.CropSeasonId == seasonId);
        }

        if (zoneId is { } zone)
        {
            tasks = tasks.Where(t =>
                (t.TargetZoneId != null ? t.TargetZoneId
                    : t.TargetRowId != null ? (Guid?)t.TargetRow!.ZoneId
                    : t.TargetPlantId != null ? (Guid?)t.TargetPlant!.PlantPosition!.PlantingRow!.ZoneId
                    : null) == zone);
        }

        var items = context.InventoryItems.AsNoTracking()
            .Where(i => i.MemberOrchardId == orchardId && i.ItemType == InventoryItemType.ConsumableMaterial);
        if (inventoryItemId is { } itemId)
        {
            items = items.Where(i => i.Id == itemId);
        }

        return from r in context.TaskResources.AsNoTracking()
               where r.ActualQuantityUsed > 0
               join t in tasks on r.CareTaskId equals t.Id
               join i in items on r.InventoryItemId equals i.Id
               select new ConsumptionLine
               {
                   TaskId = t.Id,
                   ItemId = i.Id,
                   Quantity = r.ActualQuantityUsed!.Value,
                   KnownCost = r.CostBasisAtPosting != null ? r.ActualQuantityUsed!.Value * r.CostBasisAtPosting.Value : 0m,
                   UnknownQuantity = r.CostBasisAtPosting == null ? r.ActualQuantityUsed!.Value : 0m
               };
    }

    private sealed class ConsumptionLine
    {
        public Guid TaskId { get; init; }

        public Guid ItemId { get; init; }

        public decimal Quantity { get; init; }

        public decimal KnownCost { get; init; }

        public decimal UnknownQuantity { get; init; }
    }
}
