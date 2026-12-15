using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.MaterialConsumption.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

internal sealed record ItemUse(Guid ItemId, decimal Planned, decimal Actual);

internal static class MaterialConsumptionTestData
{
    private static readonly ConcurrentBag<Guid> _verifiedTaskIds = [];

    public static readonly DateTimeOffset BaseTime = OperationalCostSummaryTestData.BaseTime;
    public static JsonSerializerOptions JsonOptions => TaskLaborCostTestData.JsonOptions;

    public static string ReportUrl(Guid orchardId, string? query = null) =>
        string.IsNullOrEmpty(query) ? $"/api/orchards/{orchardId}/material-consumption"
            : $"/api/orchards/{orchardId}/material-consumption?{query.TrimStart('?')}";

    public static async Task<MaterialConsumptionReportResponse> GetReportAsync(HttpClient client, Guid orchardId, string? query = null)
    {
        using var response = await client.GetAsync(ReportUrl(orchardId, query));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var report = await response.Content.ReadFromJsonAsync<MaterialConsumptionReportResponse>(JsonOptions);
        Assert.That(report, Is.Not.Null);
        return report!;
    }

    public static async Task<Guid> SeedUnitAsync(CustomWebApplicationFactory factory, string name)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unit = Unit.Create($"U{Guid.NewGuid():N}"[..8], name);
        db.Units.Add(unit);
        await db.SaveChangesAsync();
        return unit.Id;
    }

    public static async Task<Guid> SeedMaterialAsync(CustomWebApplicationFactory factory, Guid orchardId, Guid unitId, string itemName,
        decimal? unitCost, decimal openingQuantity = 100m)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var create = InventoryItem.CreateConsumableMaterial(orchardId, itemName, unitId);
        Assert.That(create.IsSuccess, Is.True, $"CreateConsumableMaterial must succeed: {create.Error?.Description}");
        var item = create.Value;
        var stock = unitCost.HasValue
            ? item.RecordStockReceipt(openingQuantity, unitCost.Value, BaseTime)
            : item.AdjustStock(openingQuantity, "Initial count without known cost", BaseTime);
        Assert.That(stock.IsSuccess, Is.True, $"RecordStockReceipt or AdjustStock must succeed: {stock.Error?.Description}");
        db.InventoryItems.Add(item);
        await db.SaveChangesAsync();
        return item.Id;
    }

    public static async Task<Guid> SeedToolAsync(CustomWebApplicationFactory factory, Guid orchardId, Guid unitId, string itemName, int quantity = 5)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var create = InventoryItem.CreateReusableTool(orchardId, itemName, unitId);
        Assert.That(create.IsSuccess, Is.True, $"CreateReusableTool must succeed: {create.Error?.Description}");
        var item = create.Value;
        var purchase = item.RecordToolPurchase(quantity, 100000m, BaseTime);
        Assert.That(purchase.IsSuccess, Is.True, $"RecordToolPurchase must succeed: {purchase.Error?.Description}");
        db.InventoryItems.Add(item);
        await db.SaveChangesAsync();
        return item.Id;
    }

    public static async Task<Guid> SeedSeasonTaskAsync(CustomWebApplicationFactory factory, CostOrchard o, Guid ownerId, Guid seasonId, Guid stageId,
        CareTaskTargetScope target, CareTaskStatus status, DateOnly executionDate, IReadOnlyList<ItemUse> uses,
        IReadOnlyList<Guid>? toolIds = null, Guid? zoneId = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var effectiveZoneId = zoneId ?? o.ZoneId;
        var zone = await db.Zones.SingleAsync(z => z.Id == effectiveZoneId);
        var season = await db.CropSeasons.Include(s => s.Zone).SingleAsync(s => s.Id == seasonId);
        var stage = await db.CropSeasonStages.SingleAsync(s => s.Id == stageId);
        var plant = await db.Plants.Include(p => p.PlantPosition!).ThenInclude(p => p.PlantingRow!).ThenInclude(r => r.Zone!)
            .SingleAsync(p => p.Id == o.PlantId);
        var row = plant.PlantPosition!.PlantingRow!;
        var create = target switch
        {
            CareTaskTargetScope.Plant => CareTask.CreateRoutine(o.OrchardId, season.Id, stage.Id, target, executionDate,
                CareTaskExecutionMethod.Personal, cropSeason: season, cropSeasonStage: stage, targetPlantId: plant.Id, targetPlant: plant),
            CareTaskTargetScope.SpecificPlants => CareTask.CreateRoutine(o.OrchardId, season.Id, stage.Id, target, executionDate,
                CareTaskExecutionMethod.Personal, cropSeason: season, cropSeasonStage: stage, targetZoneId: effectiveZoneId, targetZone: zone, specificPlants: [plant]),
            CareTaskTargetScope.Row => CareTask.CreateRoutine(o.OrchardId, season.Id, stage.Id, target, executionDate,
                CareTaskExecutionMethod.Personal, cropSeason: season, cropSeasonStage: stage, targetRowId: row.Id, targetRow: row, targetRowZone: zone),
            CareTaskTargetScope.Zone => CareTask.CreateRoutine(o.OrchardId, season.Id, stage.Id, target, executionDate,
                CareTaskExecutionMethod.Personal, cropSeason: season, cropSeasonStage: stage, targetZoneId: effectiveZoneId, targetZone: zone),
            _ => throw new ArgumentOutOfRangeException(nameof(target), target, "Unsupported routine target scope.")
        };
        Assert.That(create.IsSuccess, Is.True, $"CreateRoutine must succeed: {create.Error?.Description}");
        var task = create.Value;
        var tools = toolIds ?? [];
        var ids = uses.Select(u => u.ItemId).Concat(tools).ToArray();
        var items = await db.InventoryItems.Where(i => ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id);
        foreach (var use in uses)
        {
            var plan = task.AddPlannedResource(items[use.ItemId], use.Planned, BaseTime.AddMinutes(1));
            Assert.That(plan.IsSuccess, Is.True, $"AddPlannedResource must succeed: {plan.Error?.Description}");
        }
        foreach (var id in tools)
        {
            var plan = task.AddPlannedResource(items[id], 1m, BaseTime.AddMinutes(1));
            Assert.That(plan.IsSuccess, Is.True, $"AddPlannedResource must succeed: {plan.Error?.Description}");
        }

        if (status != CareTaskStatus.Scheduled)
        {
            var start = task.Start(BaseTime.AddHours(1));
            Assert.That(start.IsSuccess, Is.True, $"Start must succeed: {start.Error?.Description}");
            var complete = task.ReportCompletion(BaseTime.AddHours(2), [Guid.NewGuid()], "Done");
            Assert.That(complete.IsSuccess, Is.True, $"ReportCompletion must succeed: {complete.Error?.Description}");
            if (status == CareTaskStatus.Verified)
            {
                var verifications = uses.Select(u => TaskResourceVerificationInput.ForMaterial(items[u.ItemId], u.Actual))
                    .Concat(tools.Select(id => TaskResourceVerificationInput.ForTool(items[id], 1m, 0m, 0m))).ToList();
                var verify = task.Verify(ownerId, ownerId, BaseTime.AddHours(3), resourceVerifications: verifications, totalLaborCost: null);
                Assert.That(verify.IsSuccess, Is.True, $"Verify must succeed: {verify.Error?.Description}");
                _verifiedTaskIds.Add(task.Id);
            }
            else if (status != CareTaskStatus.Completed)
            {
                throw new ArgumentOutOfRangeException(nameof(status), status, "Unsupported task status.");
            }
        }
        db.CareTasks.Add(task);
        await db.SaveChangesAsync();
        return task.Id;
    }

    public static async Task AdjustStockAsync(CustomWebApplicationFactory factory, Guid itemId, decimal physicalQuantity)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var item = await db.InventoryItems.SingleAsync(i => i.Id == itemId);
        var result = item.AdjustStock(physicalQuantity, "Stock count correction", BaseTime.AddDays(1));
        Assert.That(result.IsSuccess, Is.True, $"AdjustStock must succeed: {result.Error?.Description}");
        await db.SaveChangesAsync();
    }

    public static async Task RetireItemAsync(CustomWebApplicationFactory factory, Guid itemId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var item = await db.InventoryItems.SingleAsync(i => i.Id == itemId);
        var result = item.Retire();
        Assert.That(result.IsSuccess, Is.True, $"Retire must succeed: {result.Error?.Description}");
        await db.SaveChangesAsync();
    }

    public static async Task<int> CountMovementsAsync(CustomWebApplicationFactory factory, Guid itemId, MovementType type)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.InventoryMovements.CountAsync(m => m.InventoryItemId == itemId && m.MovementType == type);
    }

    public static async Task DeleteVerifiedTasksAsync(CustomWebApplicationFactory factory)
    {
        var ids = _verifiedTaskIds.ToArray();
        if (ids.Length == 0)
        {
            return;
        }
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        await db.CareTasks.Where(t => ids.Contains(t.Id)).ExecuteDeleteAsync();
        _verifiedTaskIds.Clear();
    }
}
