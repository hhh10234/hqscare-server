using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.Dashboards.OrchardOperational.DTOs;
using HQSCare.Application.Features.OperationalCostSummaries.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

internal sealed record CostOrchard(
    Guid OrchardId,
    Guid ZoneId,
    string ZoneName,
    Guid RowId,
    Guid PlantId,
    Guid VarietyId,
    Guid UnitId);

internal sealed record MaterialUse(decimal Planned, decimal Actual, decimal? UnitCost);

internal static class OperationalCostSummaryTestData
{
    private static readonly ConcurrentBag<Guid> _verifiedTaskIds = [];

    public static readonly DateOnly Day = new(2026, 10, 15);
    public static readonly DateOnly PeriodStart = new(2026, 10, 1);
    public static readonly DateOnly PeriodEnd = new(2026, 10, 31);
    public static readonly DateTimeOffset BaseTime = new(2026, 10, 1, 1, 0, 0, TimeSpan.Zero);

    public static JsonSerializerOptions JsonOptions => TaskLaborCostTestData.JsonOptions;

    public static string SummaryUrl(Guid orchardId, string query) =>
        $"/api/orchards/{orchardId}/operational-cost-summary?{query.TrimStart('?')}";

    public static string PeriodQuery(
        string scope,
        DateOnly? from = null,
        DateOnly? to = null,
        Guid? targetId = null,
        int? page = null,
        int? size = null)
    {
        var fromStr = (from ?? PeriodStart).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var toStr = (to ?? PeriodEnd).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var query = $"scope={scope}&fromDate={fromStr}&toDate={toStr}";
        if (targetId.HasValue)
        {
            query += $"&targetId={targetId.Value}";
        }
        if (page.HasValue)
        {
            query += $"&pageNumber={page.Value}";
        }
        if (size.HasValue)
        {
            query += $"&pageSize={size.Value}";
        }
        return query;
    }

    public static async Task<OperationalCostSummaryDto> GetSummaryAsync(HttpClient client, Guid orchardId, string query)
    {
        var url = SummaryUrl(orchardId, query);
        using var response = await client.GetAsync(url);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var result = await response.Content.ReadFromJsonAsync<OperationalCostSummaryDto>(JsonOptions);
        Assert.That(result, Is.Not.Null);
        return result!;
    }

    public static async Task<CostOrchard> SeedOrchardAsync(CustomWebApplicationFactory factory, Guid ownerId)
    {
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(factory.Services, ownerId);

        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var plant = await db.Plants
            .Include(p => p.PlantPosition!)
                .ThenInclude(pp => pp.PlantingRow!)
                    .ThenInclude(r => r.Zone!)
            .SingleAsync(p => p.Id == seeded.PlantId);

        var row = plant.PlantPosition!.PlantingRow!;
        var zone = row.Zone!;

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var unit = Unit.Create($"U_{suffix}"[..8], "Kilogram", "KG");
        db.Units.Add(unit);
        await db.SaveChangesAsync();

        return new CostOrchard(
            seeded.OrchardId,
            zone.Id,
            zone.ZoneName,
            row.Id,
            plant.Id,
            seeded.VarietyId,
            unit.Id);
    }

    public static async Task<Guid> SeedExtraZoneAsync(CustomWebApplicationFactory factory, Guid orchardId, string zoneName) =>
        await OperationalExpenseTestData.SeedZoneAsync(factory, orchardId, zoneName);

    public static async Task<(Guid SeasonId, Guid StageId)> SeedSeasonAsync(
        CustomWebApplicationFactory factory,
        CostOrchard o,
        Guid? zoneId = null,
        bool closed = false)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var effectiveZoneId = zoneId ?? o.ZoneId;
        var zone = await db.Zones.SingleAsync(z => z.Id == effectiveZoneId);

        var today = PlantSpatialSeeder.VietnamToday();
        var startDate = today.AddDays(-60);

        var lifecycle = VarietyLifecycle.Create(o.OrchardId, o.VarietyId, startDate, 1).Value;
        var lifecycleStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
        var seasonalStage = lifecycleStage.AddSeasonalStage(10, "Flowering").Value;

        var seasonName = $"Season_{Guid.NewGuid():N}"[..20];
        var season = CropSeason.Create(
            effectiveZoneId,
            o.VarietyId,
            lifecycleStage.Id,
            lifecycle.Id,
            seasonalStage.Id,
            seasonName,
            startDate,
            baselineLifecycle: lifecycle,
            zone: zone).Value;

        var stage = season.AddStage(seasonalStage.Id, 10, "Stage 1", today.AddDays(30)).Value;

        db.VarietyLifecycles.Add(lifecycle);
        db.CropSeasons.Add(season);

        if (closed)
        {
            var closeRes = season.CloseSeason(today, allTasksFinishedOrCancelled: true);
            Assert.That(closeRes.IsSuccess, Is.True, $"CloseSeason must succeed: {closeRes.Error?.Description}");
        }

        await db.SaveChangesAsync();
        return (season.Id, stage.Id);
    }

    public static async Task<(Guid SeasonId, Guid StageId)> SeedSubsequentSeasonAsync(
        CustomWebApplicationFactory factory,
        CostOrchard o,
        Guid? zoneId = null,
        bool closed = false)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var effectiveZoneId = zoneId ?? o.ZoneId;
        var zone = await db.Zones.SingleAsync(z => z.Id == effectiveZoneId);

        var today = PlantSpatialSeeder.VietnamToday();
        var startDate = today.AddDays(-60);

        var lifecycle = await db.VarietyLifecycles
            .Include(vl => vl.Stages)
                .ThenInclude(ls => ls.SeasonalStages)
            .FirstOrDefaultAsync(vl => vl.MemberOrchardId == o.OrchardId && vl.VarietyId == o.VarietyId && vl.IsCurrent);

        LifecycleStage lifecycleStage;
        SeasonalStage seasonalStage;

        if (lifecycle is null)
        {
            lifecycle = VarietyLifecycle.Create(o.OrchardId, o.VarietyId, startDate, 1).Value;
            lifecycleStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
            seasonalStage = lifecycleStage.AddSeasonalStage(10, "Flowering").Value;
            db.VarietyLifecycles.Add(lifecycle);
        }
        else
        {
            lifecycleStage = lifecycle.Stages.First();
            seasonalStage = lifecycleStage.SeasonalStages.First();
        }

        var seasonName = $"Season_{Guid.NewGuid():N}"[..20];
        var season = CropSeason.Create(
            effectiveZoneId,
            o.VarietyId,
            lifecycleStage.Id,
            lifecycle.Id,
            seasonalStage.Id,
            seasonName,
            startDate,
            baselineLifecycle: lifecycle,
            zone: zone).Value;

        var stage = season.AddStage(seasonalStage.Id, 10, "Stage 1", today.AddDays(30)).Value;

        db.CropSeasons.Add(season);

        if (closed)
        {
            var closeRes = season.CloseSeason(today, allTasksFinishedOrCancelled: true);
            Assert.That(closeRes.IsSuccess, Is.True, $"CloseSeason must succeed: {closeRes.Error?.Description}");
        }

        await db.SaveChangesAsync();
        return (season.Id, stage.Id);
    }

    public static async Task<Guid> SeedTaskAsync(
        CustomWebApplicationFactory factory,
        CostOrchard o,
        Guid ownerId,
        CareTaskTargetScope target,
        CareTaskStatus status,
        DateOnly executionDate,
        Guid? seasonId = null,
        Guid? stageId = null,
        decimal? laborCost = null,
        IReadOnlyList<MaterialUse>? materials = null,
        Guid? zoneId = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var effectiveZoneId = zoneId ?? o.ZoneId;
        var zone = await db.Zones.SingleAsync(z => z.Id == effectiveZoneId);

        CareTask careTask;
        if (!seasonId.HasValue)
        {
            Assert.That(target, Is.EqualTo(CareTaskTargetScope.Zone), "Corrective task only supports Zone target.");
            var findingRes = Finding.Create(
                o.OrchardId,
                executionDate.AddDays(-5),
                InspectionScope.Zone,
                "Finding description",
                affectedZoneId: effectiveZoneId,
                affectedZone: zone);
            Assert.That(findingRes.IsSuccess, Is.True, $"Create finding must succeed: {findingRes.Error?.Description}");
            var finding = findingRes.Value;
            await db.Findings.AddAsync(finding);

            var taskRes = CareTask.CreateCorrective(
                o.OrchardId,
                finding.Id,
                "Corrective task",
                CareTaskTargetScope.Zone,
                executionDate,
                CareTaskExecutionMethod.Personal,
                finding: finding,
                targetZoneId: effectiveZoneId,
                targetZone: zone);
            Assert.That(taskRes.IsSuccess, Is.True, $"CreateCorrective must succeed: {taskRes.Error?.Description}");
            careTask = taskRes.Value;
        }
        else
        {
            var season = await db.CropSeasons.Include(s => s.Zone).SingleAsync(s => s.Id == seasonId.Value);
            var stage = await db.CropSeasonStages.SingleAsync(s => s.Id == stageId!.Value);
            var plant = await db.Plants
                .Include(p => p.PlantPosition!)
                    .ThenInclude(pp => pp.PlantingRow!)
                        .ThenInclude(r => r.Zone!)
                .SingleAsync(p => p.Id == o.PlantId);
            var row = plant.PlantPosition!.PlantingRow!;

            var taskRes = target switch
            {
                CareTaskTargetScope.Plant => CareTask.CreateRoutine(
                    o.OrchardId, season.Id, stage.Id, target,
                    executionDate, CareTaskExecutionMethod.Personal,
                    cropSeason: season, cropSeasonStage: stage,
                    targetPlantId: plant.Id, targetPlant: plant),
                CareTaskTargetScope.SpecificPlants => CareTask.CreateRoutine(
                    o.OrchardId, season.Id, stage.Id, target,
                    executionDate, CareTaskExecutionMethod.Personal,
                    cropSeason: season, cropSeasonStage: stage,
                    targetZoneId: effectiveZoneId, targetZone: zone, specificPlants: [plant]),
                CareTaskTargetScope.Row => CareTask.CreateRoutine(
                    o.OrchardId, season.Id, stage.Id, target,
                    executionDate, CareTaskExecutionMethod.Personal,
                    cropSeason: season, cropSeasonStage: stage,
                    targetRowId: row.Id, targetRow: row, targetRowZone: zone),
                CareTaskTargetScope.Zone => CareTask.CreateRoutine(
                    o.OrchardId, season.Id, stage.Id, target,
                    executionDate, CareTaskExecutionMethod.Personal,
                    cropSeason: season, cropSeasonStage: stage,
                    targetZoneId: effectiveZoneId, targetZone: zone),
                _ => throw new ArgumentOutOfRangeException(nameof(target), target, "Unsupported routine target scope.")
            };
            Assert.That(taskRes.IsSuccess, Is.True, $"CreateRoutine must succeed: {taskRes.Error?.Description}");
            careTask = taskRes.Value;
        }

        var createdItems = new List<(InventoryItem Item, decimal Actual)>();
        if (materials is not null && materials.Count > 0)
        {
            foreach (var m in materials)
            {
                var matRes = InventoryItem.CreateConsumableMaterial(
                    o.OrchardId,
                    $"Material {Guid.NewGuid():N}"[..20],
                    o.UnitId);
                Assert.That(matRes.IsSuccess, Is.True, $"CreateConsumableMaterial must succeed: {matRes.Error?.Description}");
                var item = matRes.Value;

                if (m.UnitCost.HasValue)
                {
                    var recRes = item.RecordStockReceipt(m.Planned + m.Actual + 10m, m.UnitCost.Value, BaseTime);
                    Assert.That(recRes.IsSuccess, Is.True, $"RecordStockReceipt must succeed: {recRes.Error?.Description}");
                }
                else
                {
                    var adjRes = item.AdjustStock(m.Planned + m.Actual + 10m, "Initial count without known cost", BaseTime);
                    Assert.That(adjRes.IsSuccess, Is.True, $"AdjustStock must succeed: {adjRes.Error?.Description}");
                }

                await db.InventoryItems.AddAsync(item);

                var planRes = careTask.AddPlannedResource(item, m.Planned, BaseTime.AddMinutes(1));
                Assert.That(planRes.IsSuccess, Is.True, $"AddPlannedResource must succeed: {planRes.Error?.Description}");

                createdItems.Add((item, m.Actual));
            }
        }

        if (status == CareTaskStatus.Cancelled)
        {
            var cancelRes = careTask.Cancel("Cancelled", BaseTime.AddHours(1));
            Assert.That(cancelRes.IsSuccess, Is.True, $"Cancel must succeed: {cancelRes.Error?.Description}");
        }
        else if (status != CareTaskStatus.Scheduled)
        {
            var startRes = careTask.Start(BaseTime.AddHours(1));
            Assert.That(startRes.IsSuccess, Is.True, $"Start must succeed: {startRes.Error?.Description}");

            var compRes = careTask.ReportCompletion(BaseTime.AddHours(2), [Guid.NewGuid()], "Done");
            Assert.That(compRes.IsSuccess, Is.True, $"ReportCompletion must succeed: {compRes.Error?.Description}");

            if (status == CareTaskStatus.Completed)
            {
                if (laborCost.HasValue)
                {
                    var laborRes = careTask.RecordLaborCost(laborCost.Value, null, null);
                    Assert.That(laborRes.IsSuccess, Is.True, $"RecordLaborCost must succeed: {laborRes.Error?.Description}");
                }
            }
            else if (status == CareTaskStatus.Verified)
            {
                IReadOnlyCollection<TaskResourceVerificationInput>? verifications = null;
                if (createdItems.Count > 0)
                {
                    verifications = createdItems
                        .Select(x => TaskResourceVerificationInput.ForMaterial(x.Item, x.Actual))
                        .ToList();
                }

                var verifyRes = careTask.Verify(
                    ownerId,
                    ownerId,
                    BaseTime.AddHours(3),
                    resourceVerifications: verifications,
                    totalLaborCost: laborCost);
                Assert.That(verifyRes.IsSuccess, Is.True, $"Verify must succeed: {verifyRes.Error?.Description}");
                _verifiedTaskIds.Add(careTask.Id);
            }
            else
            {
                throw new ArgumentOutOfRangeException(nameof(status), status, $"Unsupported task status: {status}");
            }
        }

        await db.CareTasks.AddAsync(careTask);
        await db.SaveChangesAsync();
        return careTask.Id;
    }

    public static async Task<Guid> SeedExpenseAsync(
        CustomWebApplicationFactory factory,
        Guid orchardId,
        DateOnly date,
        decimal amount,
        ExpenseCategory category = ExpenseCategory.Other,
        Guid? taskId = null,
        Guid? zoneId = null,
        Guid? seasonId = null)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        CareTask? task = null;
        if (taskId.HasValue)
        {
            task = await db.CareTasks.SingleAsync(t => t.Id == taskId.Value);
        }

        Zone? zone = null;
        if (zoneId.HasValue)
        {
            zone = await db.Zones.SingleAsync(z => z.Id == zoneId.Value);
        }

        CropSeason? season = null;
        if (seasonId.HasValue)
        {
            season = await db.CropSeasons
                .Include(s => s.Zone)
                .SingleAsync(s => s.Id == seasonId.Value);
        }

        var expenseRes = OperationalExpense.Create(
            orchardId,
            date,
            amount,
            category,
            note: "Seeded test expense",
            relatedZoneId: zoneId,
            relatedCropSeasonId: seasonId,
            relatedCareTaskId: taskId,
            relatedCropSeason: season,
            relatedZone: zone,
            relatedCareTask: task);

        Assert.That(expenseRes.IsSuccess, Is.True, $"OperationalExpense.Create must succeed: {expenseRes.Error?.Description}");
        var expense = expenseRes.Value;
        await db.OperationalExpenses.AddAsync(expense);
        await db.SaveChangesAsync();
        return expense.Id;
    }

    public static async Task ForceExpenseLinksAsync(
        CustomWebApplicationFactory factory,
        Guid expenseId,
        Guid? taskId,
        Guid? zoneId,
        Guid? seasonId)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        await db.OperationalExpenses
            .Where(e => e.Id == expenseId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(e => e.RelatedCareTaskId, taskId)
                .SetProperty(e => e.RelatedZoneId, zoneId)
                .SetProperty(e => e.RelatedCropSeasonId, seasonId));
    }

    public static async Task SeedToolPurchaseAsync(
        CustomWebApplicationFactory factory,
        CostOrchard o,
        DateTimeOffset movementDate,
        decimal amount,
        bool unknownAmount = false)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var toolRes = InventoryItem.CreateReusableTool(
            o.OrchardId,
            $"Tool_{Guid.NewGuid():N}"[..20],
            o.UnitId);
        Assert.That(toolRes.IsSuccess, Is.True, $"CreateReusableTool must succeed: {toolRes.Error?.Description}");
        var tool = toolRes.Value;

        var purchaseRes = tool.RecordToolPurchase(1, amount, movementDate);
        Assert.That(purchaseRes.IsSuccess, Is.True, $"RecordToolPurchase must succeed: {purchaseRes.Error?.Description}");

        await db.InventoryItems.AddAsync(tool);
        await db.SaveChangesAsync();

        if (unknownAmount)
        {
            await db.InventoryMovements
                .Where(m => m.InventoryItemId == tool.Id && m.MovementType == MovementType.ToolPurchase)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Amount, (decimal?)null));
        }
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

    public static async Task<OrchardOperationalDashboardDto> GetDashboardAsync(HttpClient client)
    {
        using var response = await client.GetAsync("/api/dashboards/orchard-operational");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var result = await response.Content.ReadFromJsonAsync<OrchardOperationalDashboardDto>(JsonOptions);
        Assert.That(result, Is.Not.Null);
        return result!;
    }
}
