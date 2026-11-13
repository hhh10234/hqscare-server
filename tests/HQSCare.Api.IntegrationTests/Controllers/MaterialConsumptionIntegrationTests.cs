using System.Net;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class MaterialConsumptionIntegrationTests
{
    private readonly List<HttpClient> _disposables = [];
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp() => _factory = new CustomWebApplicationFactory();

    [SetUp]
    public void SetUp()
    {
        _disposables.Clear();
        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
        foreach (var client in _disposables)
        {
            client.Dispose();
        }
        _disposables.Clear();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDown()
    {
        await MaterialConsumptionTestData.DeleteVerifiedTasksAsync(_factory);
        await OperationalCostSummaryTestData.DeleteVerifiedTasksAsync(_factory);
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task Report_VerifiedTasks_GroupsQuantityTaskCountAndCostPerItem()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (season, stage) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var alpha = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Alpha fertilizer", 40000m);
        var beta = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Beta pesticide", 120000m);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Verified,
            OperationalCostSummaryTestData.Day, [new(alpha, 3m, 2.5m), new(beta, 2m, 1.25m)]);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Verified,
            OperationalCostSummaryTestData.Day.AddDays(1), [new(alpha, 2m, 1.5m)]);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var unit = await db.Units.AsNoTracking().SingleAsync(u => u.Id == o.UnitId);
        var report = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId);

        Assert.Multiple(() =>
        {
            Assert.That(report.HasConsumption, Is.True);
            Assert.That(report.ItemCount, Is.EqualTo(2));
            Assert.That(report.TaskCount, Is.EqualTo(2));
            Assert.That(report.TotalEstimatedCost, Is.EqualTo(310000m));
            Assert.That(report.HasUnknownCostBasis, Is.False);
            Assert.That(report.Rows.Metadata.TotalCount, Is.EqualTo(2));
            Assert.That(report.Rows.Items, Has.Count.EqualTo(2));
            var a = report.Rows.Items[0];
            var b = report.Rows.Items[1];
            Assert.That(a.InventoryItemId, Is.EqualTo(alpha));
            Assert.That(a.QuantityUsed, Is.EqualTo(4m));
            Assert.That(a.TaskCount, Is.EqualTo(2));
            Assert.That(a.EstimatedCost, Is.EqualTo(160000m));
            Assert.That(a.HasUnknownCostBasis, Is.False);
            Assert.That(a.UnknownCostQuantity, Is.EqualTo(0m));
            Assert.That(a.ItemStatus, Is.EqualTo(InventoryItemStatus.Active));
            Assert.That(a.StockUnitId, Is.EqualTo(o.UnitId));
            Assert.That(a.StockUnitCode, Is.EqualTo(unit.Code));
            Assert.That(a.StockUnitName, Is.EqualTo(unit.Name));
            Assert.That(a.InputProductId, Is.Null);
            Assert.That(b.InventoryItemId, Is.EqualTo(beta));
            Assert.That(b.QuantityUsed, Is.EqualTo(1.25m));
            Assert.That(b.TaskCount, Is.EqualTo(1));
            Assert.That(b.EstimatedCost, Is.EqualTo(150000m));
            Assert.That(report.CropSeasonId, Is.Null);
            Assert.That(report.ZoneId, Is.Null);
            Assert.That(report.InventoryItemId, Is.Null);
            Assert.That(report.FromDate, Is.Null);
            Assert.That(report.ToDate, Is.Null);
        });
    }

    [Test]
    public async Task Report_CountsOnlyVerifiedActualUse()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (season, stage) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var alpha = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Alpha", 10000m);
        var beta = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Beta", 10000m);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Verified, OperationalCostSummaryTestData.Day, [new(alpha, 5m, 2m)]);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Completed, OperationalCostSummaryTestData.Day, [new(alpha, 4m, 0m)]);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Scheduled, OperationalCostSummaryTestData.Day, [new(alpha, 3m, 0m)]);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Verified, OperationalCostSummaryTestData.Day, [new(beta, 2m, 0m)]);
        var report = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId);
        Assert.Multiple(() =>
        {
            Assert.That(report.ItemCount, Is.EqualTo(1));
            Assert.That(report.TaskCount, Is.EqualTo(1));
            Assert.That(report.Rows.Items, Has.Count.EqualTo(1));
            Assert.That(report.Rows.Items[0].InventoryItemId, Is.EqualTo(alpha));
            Assert.That(report.Rows.Items[0].QuantityUsed, Is.EqualTo(2m));
            Assert.That(report.Rows.Items[0].TaskCount, Is.EqualTo(1));
            Assert.That(report.Rows.Items[0].EstimatedCost, Is.EqualTo(20000m));
            Assert.That(report.Rows.Items.Any(r => r.InventoryItemId == beta), Is.False);
        });
    }

    [Test]
    public async Task Report_ExcludesStockAdjustmentsToolsAndConsumptionMovements()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (season, stage) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var alpha = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Alpha", 10000m, 50m);
        await MaterialConsumptionTestData.AdjustStockAsync(_factory, alpha, 20m);
        var tool = await MaterialConsumptionTestData.SeedToolAsync(_factory, o.OrchardId, o.UnitId, "Sprayer");
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Verified, OperationalCostSummaryTestData.Day, [new(alpha, 5m, 3m)], [tool]);
        var adjustments = await MaterialConsumptionTestData.CountMovementsAsync(_factory, alpha, MovementType.Adjustment);
        var consumptions = await MaterialConsumptionTestData.CountMovementsAsync(_factory, alpha, MovementType.Consumption);
        var report = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId);
        Assert.Multiple(() =>
        {
            Assert.That(adjustments, Is.GreaterThanOrEqualTo(1));
            Assert.That(consumptions, Is.EqualTo(1));
            Assert.That(report.ItemCount, Is.EqualTo(1));
            Assert.That(report.Rows.Items, Has.Count.EqualTo(1));
            Assert.That(report.Rows.Items[0].InventoryItemId, Is.EqualTo(alpha));
            Assert.That(report.Rows.Items[0].QuantityUsed, Is.EqualTo(3m));
            Assert.That(report.Rows.Items[0].EstimatedCost, Is.EqualTo(30000m));
            Assert.That(report.Rows.Items.Any(r => r.InventoryItemId == tool), Is.False);
        });
    }

    [Test]
    public async Task Report_UnknownCostBasis_ReturnsKnownCostFlagAndUnknownQuantity()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (season, stage) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var alpha = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Alpha", 20000m);
        var beta = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Beta", null);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Verified, OperationalCostSummaryTestData.Day, [new(alpha, 3m, 2m), new(beta, 2m, 1.5m)]);
        var report = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId);
        Assert.Multiple(() =>
        {
            Assert.That(report.Rows.Items, Has.Count.EqualTo(2));
            var a = report.Rows.Items[0];
            var b = report.Rows.Items[1];
            Assert.That(a.InventoryItemId, Is.EqualTo(alpha));
            Assert.That(a.EstimatedCost, Is.EqualTo(40000m));
            Assert.That(a.HasUnknownCostBasis, Is.False);
            Assert.That(a.UnknownCostQuantity, Is.EqualTo(0m));
            Assert.That(b.InventoryItemId, Is.EqualTo(beta));
            Assert.That(b.QuantityUsed, Is.EqualTo(1.5m));
            Assert.That(b.EstimatedCost, Is.EqualTo(0m));
            Assert.That(b.HasUnknownCostBasis, Is.True);
            Assert.That(b.UnknownCostQuantity, Is.EqualTo(1.5m));
            Assert.That(report.TotalEstimatedCost, Is.EqualTo(40000m));
            Assert.That(report.HasUnknownCostBasis, Is.True);
        });
    }

    [Test]
    public async Task Report_RowsCarryOwnStockUnit_NoCrossItemQuantityTotal()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (season, stage) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var liter = await MaterialConsumptionTestData.SeedUnitAsync(_factory, "Liter");
        var alpha = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Alpha", 1000m);
        var beta = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, liter, "Beta", 2000m);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Verified, OperationalCostSummaryTestData.Day, [new(alpha, 3m, 2m), new(beta, 3m, 3m)]);
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var units = await db.Units.AsNoTracking().Where(u => u.Id == o.UnitId || u.Id == liter).ToDictionaryAsync(u => u.Id);
        var report = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId);
        using var response = await client.GetAsync(MaterialConsumptionTestData.ReportUrl(o.OrchardId));
        var raw = await response.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(raw);
        Assert.Multiple(() =>
        {
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(report.Rows.Items, Has.Count.EqualTo(2));
            var a = report.Rows.Items[0];
            var b = report.Rows.Items[1];
            Assert.That(a.InventoryItemId, Is.EqualTo(alpha));
            Assert.That(a.StockUnitId, Is.EqualTo(o.UnitId));
            Assert.That(a.StockUnitCode, Is.EqualTo(units[o.UnitId].Code));
            Assert.That(a.StockUnitName, Is.EqualTo(units[o.UnitId].Name));
            Assert.That(b.InventoryItemId, Is.EqualTo(beta));
            Assert.That(b.StockUnitId, Is.EqualTo(liter));
            Assert.That(b.StockUnitCode, Is.EqualTo(units[liter].Code));
            Assert.That(b.StockUnitName, Is.EqualTo(units[liter].Name));
            Assert.That(json.RootElement.EnumerateObject().Any(p => p.Name.Contains("quantity", StringComparison.OrdinalIgnoreCase)), Is.False);
        });
    }

    [Test]
    public async Task Filter_CropSeason_IncludesOnlyTasksOfSeason()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (season, stage) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var zoneB = await OperationalCostSummaryTestData.SeedExtraZoneAsync(_factory, o.OrchardId, "Zone B");
        var (seasonB, stageB) = await OperationalCostSummaryTestData.SeedSubsequentSeasonAsync(_factory, o, zoneId: zoneB);
        var alpha = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Alpha", 1000m);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Verified, OperationalCostSummaryTestData.Day, [new(alpha, 3m, 2m)]);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, seasonB, stageB, CareTaskTargetScope.Zone, CareTaskStatus.Verified, OperationalCostSummaryTestData.Day, [new(alpha, 4m, 3m)], zoneId: zoneB);
        await OperationalCostSummaryTestData.SeedTaskAsync(_factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Verified, OperationalCostSummaryTestData.Day, seasonId: null, materials: [new MaterialUse(1m, 4m, 5000m)]);
        var filtered = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, $"cropSeasonId={season}");
        var all = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId);
        Assert.Multiple(() =>
        {
            Assert.That(filtered.CropSeasonId, Is.EqualTo(season));
            Assert.That(filtered.ItemCount, Is.EqualTo(1));
            Assert.That(filtered.TaskCount, Is.EqualTo(1));
            Assert.That(filtered.Rows.Items, Has.Count.EqualTo(1));
            Assert.That(filtered.Rows.Items[0].InventoryItemId, Is.EqualTo(alpha));
            Assert.That(filtered.Rows.Items[0].QuantityUsed, Is.EqualTo(2m));
            Assert.That(all.Rows.Items, Has.Count.EqualTo(2));
            Assert.That(all.TaskCount, Is.EqualTo(3));
            Assert.That(all.Rows.Items.Single(r => r.InventoryItemId == alpha).QuantityUsed, Is.EqualTo(5m));
            Assert.That(all.Rows.Items.Single(r => r.InventoryItemId != alpha).QuantityUsed, Is.EqualTo(4m));
        });
    }

    [Test]
    public async Task Filter_Zone_UsesZoneDerivedFromTaskTarget()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (season, stage) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var zoneB = await OperationalCostSummaryTestData.SeedExtraZoneAsync(_factory, o.OrchardId, "Zone B");
        var (seasonB, stageB) = await OperationalCostSummaryTestData.SeedSubsequentSeasonAsync(_factory, o, zoneId: zoneB);
        var alpha = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Alpha", 1000m);
        foreach (var target in new[] { CareTaskTargetScope.Zone, CareTaskTargetScope.Row, CareTaskTargetScope.Plant, CareTaskTargetScope.SpecificPlants })
        {
            await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, target, CareTaskStatus.Verified, OperationalCostSummaryTestData.Day, [new(alpha, 2m, 1m)]);
        }
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, seasonB, stageB, CareTaskTargetScope.Zone, CareTaskStatus.Verified, OperationalCostSummaryTestData.Day, [new(alpha, 11m, 10m)], zoneId: zoneB);
        var primary = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, $"zoneId={o.ZoneId}");
        var secondary = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, $"zoneId={zoneB}");
        Assert.Multiple(() =>
        {
            Assert.That(primary.Rows.Items, Has.Count.EqualTo(1));
            Assert.That(primary.Rows.Items[0].InventoryItemId, Is.EqualTo(alpha));
            Assert.That(primary.Rows.Items[0].QuantityUsed, Is.EqualTo(4m));
            Assert.That(primary.TaskCount, Is.EqualTo(4));
            Assert.That(secondary.Rows.Items, Has.Count.EqualTo(1));
            Assert.That(secondary.Rows.Items[0].InventoryItemId, Is.EqualTo(alpha));
            Assert.That(secondary.Rows.Items[0].QuantityUsed, Is.EqualTo(10m));
            Assert.That(secondary.TaskCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Filter_InventoryItem_ReturnsOnlyThatItem()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (season, stage) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var alpha = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Alpha", 1000m);
        var beta = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Beta", 2000m);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Verified, OperationalCostSummaryTestData.Day, [new(alpha, 3m, 2m), new(beta, 2m, 1m)]);
        var report = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, $"inventoryItemId={beta}");
        Assert.Multiple(() =>
        {
            Assert.That(report.InventoryItemId, Is.EqualTo(beta));
            Assert.That(report.ItemCount, Is.EqualTo(1));
            Assert.That(report.TotalEstimatedCost, Is.EqualTo(2000m));
            Assert.That(report.Rows.Items, Has.Count.EqualTo(1));
            Assert.That(report.Rows.Items[0].InventoryItemId, Is.EqualTo(beta));
            Assert.That(report.Rows.Items[0].QuantityUsed, Is.EqualTo(1m));
        });
    }

    [Test]
    public async Task Filter_Combined_AppliesAnd_SeasonOfOtherZoneReturnsEmpty()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (season, stage) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var zoneB = await OperationalCostSummaryTestData.SeedExtraZoneAsync(_factory, o.OrchardId, "Zone B");
        var (seasonB, stageB) = await OperationalCostSummaryTestData.SeedSubsequentSeasonAsync(_factory, o, zoneId: zoneB);
        var alpha = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Alpha", 1000m);
        var beta = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Beta", 1000m);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Verified, OperationalCostSummaryTestData.Day, [new(alpha, 3m, 2m), new(beta, 2m, 1m)]);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, seasonB, stageB, CareTaskTargetScope.Zone, CareTaskStatus.Verified, OperationalCostSummaryTestData.Day, [new(alpha, 4m, 3m)], zoneId: zoneB);
        var item = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, $"cropSeasonId={season}&inventoryItemId={alpha}");
        var zone = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, $"cropSeasonId={season}&zoneId={o.ZoneId}");
        var empty = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, $"cropSeasonId={season}&zoneId={zoneB}");
        Assert.Multiple(() =>
        {
            Assert.That(item.Rows.Items, Has.Count.EqualTo(1));
            Assert.That(item.Rows.Items[0].InventoryItemId, Is.EqualTo(alpha));
            Assert.That(item.Rows.Items[0].QuantityUsed, Is.EqualTo(2m));
            Assert.That(zone.Rows.Items, Has.Count.EqualTo(2));
            Assert.That(zone.Rows.Items[0].InventoryItemId, Is.EqualTo(alpha));
            Assert.That(zone.Rows.Items[0].QuantityUsed, Is.EqualTo(2m));
            Assert.That(zone.Rows.Items[1].InventoryItemId, Is.EqualTo(beta));
            Assert.That(zone.Rows.Items[1].QuantityUsed, Is.EqualTo(1m));
            Assert.That(empty.HasConsumption, Is.False);
            Assert.That(empty.ItemCount, Is.EqualTo(0));
            Assert.That(empty.Rows.Items, Is.Empty);
        });
    }

    [Test]
    public async Task Period_ExecutionDateInclusive_OpenEndedBounds()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (season, stage) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var alpha = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Alpha", 1000m);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Verified, new DateOnly(2026, 10, 1), [new(alpha, 2m, 1m)]);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Verified, new DateOnly(2026, 10, 15), [new(alpha, 3m, 2m)]);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Verified, new DateOnly(2026, 10, 31), [new(alpha, 5m, 4m)]);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Verified, new DateOnly(2026, 11, 1), [new(alpha, 9m, 8m)]);
        var inclusive = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, "fromDate=2026-10-01&toDate=2026-10-31");
        var afterStart = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, "fromDate=2026-10-02&toDate=2026-10-31");
        var beforeEnd = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, "fromDate=2026-10-01&toDate=2026-10-30");
        var from = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, "fromDate=2026-10-15");
        var to = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, "toDate=2026-10-15");
        var all = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId);
        Assert.Multiple(() =>
        {
            Assert.That(inclusive.Rows.Items.Single().QuantityUsed, Is.EqualTo(7m));
            Assert.That(afterStart.Rows.Items.Single().QuantityUsed, Is.EqualTo(6m));
            Assert.That(beforeEnd.Rows.Items.Single().QuantityUsed, Is.EqualTo(3m));
            Assert.That(from.Rows.Items.Single().QuantityUsed, Is.EqualTo(14m));
            Assert.That(to.Rows.Items.Single().QuantityUsed, Is.EqualTo(3m));
            Assert.That(all.Rows.Items.Single().QuantityUsed, Is.EqualTo(15m));
        });
    }
}
