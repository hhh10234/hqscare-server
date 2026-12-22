using System.Globalization;
using System.Net;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.OperationalCostSummaries.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using NUnit.Framework;
using HQSCare.Application.Features.OperationalCostSummaries.Common;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class OperationalCostSummaryIntegrationTests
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
        await OperationalCostSummaryTestData.DeleteVerifiedTasksAsync(_factory);
        await _factory.DisposeAsync();
    }

    [Test]
    public async Task TaskScope_VerifiedTask_SumsConsumableLaborAndLinkedExpense()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (seasonId, stageId) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);

        var materials = new[] { new MaterialUse(3m, 2m, 15000m) };
        var taskId = await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Verified,
            OperationalCostSummaryTestData.Day, seasonId, stageId, laborCost: 200000m, materials: materials);

        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 50000m,
            ExpenseCategory.Transport, taskId: taskId);

        var query = OperationalCostSummaryTestData.PeriodQuery("Task");
        var summary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, query);

        Assert.Multiple(() =>
        {
            Assert.That(summary.Scope, Is.EqualTo(CostSummaryScope.Task));
            Assert.That(summary.HasCostData, Is.True);
            Assert.That(summary.Rows.Items, Has.Count.EqualTo(1));

            var row = summary.Rows.Items[0];
            Assert.That(row.TargetId, Is.EqualTo(taskId));
            Assert.That(row.ConsumableCost, Is.EqualTo(30000m));
            Assert.That(row.LaborCost, Is.EqualTo(200000m));
            Assert.That(row.DirectExpenses, Is.EqualTo(50000m));
            Assert.That(row.EstimatedOperationalCost, Is.EqualTo(280000m));
            Assert.That(row.TaskCount, Is.EqualTo(1));
            Assert.That(row.UnrecordedLaborTaskCount, Is.EqualTo(0));
            Assert.That(row.HasUnknownConsumableCost, Is.False);
            Assert.That(row.HasUnrecordedLaborCost, Is.False);
            Assert.That(row.HasInconsistentAttribution, Is.False);
            Assert.That(row.TaskType, Is.EqualTo(CareTaskType.RoutineCare));
            Assert.That(row.TaskStatus, Is.EqualTo(CareTaskStatus.Verified));
            Assert.That(row.ExecutionDate, Is.EqualTo(OperationalCostSummaryTestData.Day));
            Assert.That(row.ZoneId, Is.EqualTo(o.ZoneId));
            Assert.That(row.ZoneName, Is.EqualTo(o.ZoneName));
            Assert.That(row.CropSeasonId, Is.EqualTo(seasonId));

            Assert.That(summary.Allocated.ConsumableCost, Is.EqualTo(30000m));
            Assert.That(summary.Allocated.LaborCost, Is.EqualTo(200000m));
            Assert.That(summary.Allocated.DirectExpenses, Is.EqualTo(50000m));
            Assert.That(summary.Allocated.EstimatedOperationalCost, Is.EqualTo(280000m));
            Assert.That(summary.Allocated.TaskCount, Is.EqualTo(1));
            Assert.That(summary.Allocated.UnrecordedLaborTaskCount, Is.EqualTo(0));

            Assert.That(summary.Unallocated, Is.Not.Null);
            Assert.That(summary.Unallocated!.ConsumableCost, Is.EqualTo(0m));
            Assert.That(summary.Unallocated!.LaborCost, Is.EqualTo(0m));
            Assert.That(summary.Unallocated!.DirectExpenses, Is.EqualTo(0m));
            Assert.That(summary.Unallocated!.EstimatedOperationalCost, Is.EqualTo(0m));
            Assert.That(summary.Unallocated!.TaskCount, Is.EqualTo(0));
            Assert.That(summary.Unallocated!.UnrecordedLaborTaskCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task TaskScope_ExpenseOnScheduledTask_AppearsAsTaskRow()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);

        var outsideDate = new DateOnly(2026, 12, 1);
        var taskId = await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Scheduled,
            outsideDate);

        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 70000m,
            taskId: taskId);

        var query = OperationalCostSummaryTestData.PeriodQuery("Task");
        var summary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, query);

        Assert.Multiple(() =>
        {
            Assert.That(summary.Rows.Items, Has.Count.EqualTo(1));
            var row = summary.Rows.Items[0];
            Assert.That(row.TargetId, Is.EqualTo(taskId));
            Assert.That(row.TaskStatus, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(row.DirectExpenses, Is.EqualTo(70000m));
            Assert.That(row.ConsumableCost, Is.EqualTo(0m));
            Assert.That(row.LaborCost, Is.EqualTo(0m));
            Assert.That(row.TaskCount, Is.EqualTo(0));
            Assert.That(row.EstimatedOperationalCost, Is.EqualTo(70000m));
        });
    }

    [Test]
    public async Task ZoneScope_RollsUpTasksTargetingZoneRowPlantAndSpecificPlants()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (seasonId, stageId) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);

        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            OperationalCostSummaryTestData.Day, seasonId, stageId, laborCost: 1000m);
        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Row, CareTaskStatus.Completed,
            OperationalCostSummaryTestData.Day, seasonId, stageId, laborCost: 2000m);
        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Plant, CareTaskStatus.Completed,
            OperationalCostSummaryTestData.Day, seasonId, stageId, laborCost: 3000m);
        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.SpecificPlants, CareTaskStatus.Completed,
            OperationalCostSummaryTestData.Day, seasonId, stageId, laborCost: 4000m);

        var query = OperationalCostSummaryTestData.PeriodQuery("Zone");
        using var response = await client.GetAsync(OperationalCostSummaryTestData.SummaryUrl(o.OrchardId, query));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var wireRows = json.RootElement.GetProperty("rows").GetProperty("items");
        Assert.That(wireRows.GetArrayLength(), Is.EqualTo(1));
        var summary = json.RootElement.Deserialize<OperationalCostSummaryResponse>(OperationalCostSummaryTestData.JsonOptions)!;

        Assert.Multiple(() =>
        {
            Assert.That(summary.Rows.Items, Has.Count.EqualTo(1));
            var row = summary.Rows.Items[0];
            Assert.That(row.ZoneId, Is.EqualTo(o.ZoneId));
            Assert.That(wireRows[0].TryGetProperty("zoneCode", out _), Is.False);
            Assert.That(row.ZoneName, Is.EqualTo(o.ZoneName));
            Assert.That(row.LaborCost, Is.EqualTo(10000m));
            Assert.That(row.TaskCount, Is.EqualTo(4));
            Assert.That(summary.Unallocated!.TaskCount, Is.EqualTo(0));
        });
    }

    [Test]
    public async Task ZoneScope_IncludesZoneLinkedAndSeasonLinkedExpenses()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (seasonId, _) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var zone2Id = await OperationalCostSummaryTestData.SeedExtraZoneAsync(_factory, o.OrchardId, "Zone 9 Extra");

        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 11000m, zoneId: o.ZoneId);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 22000m, seasonId: seasonId);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 33000m, zoneId: zone2Id);

        var query = OperationalCostSummaryTestData.PeriodQuery("Zone");
        var summary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, query);

        Assert.Multiple(() =>
        {
            Assert.That(summary.Rows.Items, Has.Count.EqualTo(2));
            var row1 = summary.Rows.Items[0];
            var row2 = summary.Rows.Items[1];

            Assert.That(row1.ZoneId, Is.EqualTo(o.ZoneId));
            Assert.That(row1.ZoneName, Is.EqualTo("Zone 1"));
            Assert.That(row1.DirectExpenses, Is.EqualTo(33000m));

            Assert.That(row2.ZoneId, Is.EqualTo(zone2Id));
            Assert.That(row2.ZoneName, Is.EqualTo("Zone 9 Extra"));
            Assert.That(row2.DirectExpenses, Is.EqualTo(33000m));

            Assert.That(summary.Allocated.DirectExpenses, Is.EqualTo(66000m));
            Assert.That(summary.Unallocated!.DirectExpenses, Is.EqualTo(0m));
        });
    }

    [Test]
    public async Task CropSeasonScope_IncludesTaskCostsSeasonAndTaskLinkedExpenses()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (seasonId, stageId) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);

        var taskId = await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            OperationalCostSummaryTestData.Day, seasonId, stageId, laborCost: 5000m);

        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 6000m, seasonId: seasonId);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 7000m, taskId: taskId);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 8000m, zoneId: o.ZoneId);

        var query = OperationalCostSummaryTestData.PeriodQuery("CropSeason");
        var summary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, query);

        Assert.Multiple(() =>
        {
            Assert.That(summary.Rows.Items, Has.Count.EqualTo(1));
            var row = summary.Rows.Items[0];
            Assert.That(row.CropSeasonId, Is.EqualTo(seasonId));
            Assert.That(row.LaborCost, Is.EqualTo(5000m));
            Assert.That(row.DirectExpenses, Is.EqualTo(13000m));
            Assert.That(row.EstimatedOperationalCost, Is.EqualTo(18000m));
            Assert.That(row.CropSeasonName, Is.Not.Null.And.Not.Empty);
            Assert.That(row.CropSeasonStatus, Is.EqualTo(CropSeasonStatus.Active));
            Assert.That(row.StartDate, Is.EqualTo(PlantSpatialSeeder.VietnamToday().AddDays(-60)));
            Assert.That(row.ZoneId, Is.EqualTo(o.ZoneId));
            Assert.That(summary.Unallocated!.DirectExpenses, Is.EqualTo(8000m));
        });
    }

    [Test]
    public async Task CropSeasonScope_ClosedSeason_IsIncluded()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (seasonId, _) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o, closed: true);

        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 9000m, seasonId: seasonId);

        var query = OperationalCostSummaryTestData.PeriodQuery("CropSeason");
        var summary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, query);

        Assert.Multiple(() =>
        {
            Assert.That(summary.Rows.Items, Has.Count.EqualTo(1));
            var row = summary.Rows.Items[0];
            Assert.That(row.CropSeasonId, Is.EqualTo(seasonId));
            Assert.That(row.CropSeasonStatus, Is.EqualTo(CropSeasonStatus.Closed));
            Assert.That(row.EndDate, Is.Not.Null);
            Assert.That(row.DirectExpenses, Is.EqualTo(9000m));
        });
    }

    [Test]
    public async Task Scopes_OutOfScopeExpensesAndTasks_ReportedAsUnallocated()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (seasonId, stageId) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);

        var t1 = await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            OperationalCostSummaryTestData.Day, seasonId, stageId, laborCost: 1000m);
        var t2 = await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            OperationalCostSummaryTestData.Day, laborCost: 2000m);

        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 100m, taskId: t1);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 200m, taskId: t2);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 300m, zoneId: o.ZoneId);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 400m, seasonId: seasonId);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 500m);

        var taskSummary = await OperationalCostSummaryTestData.GetSummaryAsync(
            client, o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("Task"));
        var zoneSummary = await OperationalCostSummaryTestData.GetSummaryAsync(
            client, o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("Zone"));
        var seasonSummary = await OperationalCostSummaryTestData.GetSummaryAsync(
            client, o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("CropSeason"));

        Assert.Multiple(() =>
        {
            // Task Scope
            Assert.That(taskSummary.Allocated.LaborCost, Is.EqualTo(3000m));
            Assert.That(taskSummary.Allocated.DirectExpenses, Is.EqualTo(300m));
            Assert.That(taskSummary.Allocated.TaskCount, Is.EqualTo(2));
            Assert.That(taskSummary.Unallocated!.LaborCost, Is.EqualTo(0m));
            Assert.That(taskSummary.Unallocated!.DirectExpenses, Is.EqualTo(1200m));
            Assert.That(taskSummary.Unallocated!.TaskCount, Is.EqualTo(0));

            // Zone Scope
            Assert.That(zoneSummary.Allocated.LaborCost, Is.EqualTo(3000m));
            Assert.That(zoneSummary.Allocated.DirectExpenses, Is.EqualTo(1000m));
            Assert.That(zoneSummary.Unallocated!.DirectExpenses, Is.EqualTo(500m));
            Assert.That(zoneSummary.Unallocated!.TaskCount, Is.EqualTo(0));

            // CropSeason Scope
            Assert.That(seasonSummary.Allocated.LaborCost, Is.EqualTo(1000m));
            Assert.That(seasonSummary.Allocated.DirectExpenses, Is.EqualTo(500m));
            Assert.That(seasonSummary.Allocated.TaskCount, Is.EqualTo(1));
            Assert.That(seasonSummary.Unallocated!.LaborCost, Is.EqualTo(2000m));
            Assert.That(seasonSummary.Unallocated!.DirectExpenses, Is.EqualTo(1000m));
            Assert.That(seasonSummary.Unallocated!.TaskCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Scopes_AllocatedPlusUnallocated_IsEqualAcrossScopes()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (seasonId, stageId) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);

        var t1 = await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            OperationalCostSummaryTestData.Day, seasonId, stageId, laborCost: 1000m);
        var t2 = await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            OperationalCostSummaryTestData.Day, laborCost: 2000m);

        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 100m, taskId: t1);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 200m, taskId: t2);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 300m, zoneId: o.ZoneId);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 400m, seasonId: seasonId);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 500m);

        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Verified,
            OperationalCostSummaryTestData.Day, seasonId, stageId, laborCost: 0m,
            materials: [new MaterialUse(2m, 2m, 1000m)]);

        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            OperationalCostSummaryTestData.Day, laborCost: null);

        var taskSummary = await OperationalCostSummaryTestData.GetSummaryAsync(
            client, o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("Task"));
        var zoneSummary = await OperationalCostSummaryTestData.GetSummaryAsync(
            client, o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("Zone"));
        var seasonSummary = await OperationalCostSummaryTestData.GetSummaryAsync(
            client, o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("CropSeason"));

        var summaries = new[] { taskSummary, zoneSummary, seasonSummary };

        Assert.Multiple(() =>
        {
            foreach (var s in summaries)
            {
                var totalConsumable = s.Allocated.ConsumableCost + s.Unallocated!.ConsumableCost;
                var totalLabor = s.Allocated.LaborCost + s.Unallocated!.LaborCost;
                var totalDirect = s.Allocated.DirectExpenses + s.Unallocated!.DirectExpenses;
                var totalTaskCount = s.Allocated.TaskCount + s.Unallocated!.TaskCount;
                var totalUnrecordedLabor = s.Allocated.UnrecordedLaborTaskCount + s.Unallocated!.UnrecordedLaborTaskCount;

                Assert.That(totalConsumable, Is.EqualTo(2000m), $"{s.Scope} total consumable mismatch");
                Assert.That(totalLabor, Is.EqualTo(3000m), $"{s.Scope} total labor mismatch");
                Assert.That(totalDirect, Is.EqualTo(1500m), $"{s.Scope} total direct mismatch");
                Assert.That(totalTaskCount, Is.EqualTo(4), $"{s.Scope} total task count mismatch");
                Assert.That(totalUnrecordedLabor, Is.EqualTo(1), $"{s.Scope} total unrecorded labor mismatch");
            }
        });
    }

    [Test]
    public async Task Period_FiltersTasksByExecutionDateAndExpensesByExpenseDate_Inclusive()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);

        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            new DateOnly(2026, 9, 30), laborCost: 1m);
        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            new DateOnly(2026, 10, 1), laborCost: 10m);
        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            new DateOnly(2026, 10, 31), laborCost: 100m);
        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            new DateOnly(2026, 11, 1), laborCost: 1000m);

        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, new DateOnly(2026, 9, 30), 5m);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, new DateOnly(2026, 10, 1), 50m);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, new DateOnly(2026, 10, 31), 500m);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, new DateOnly(2026, 11, 1), 5000m);

        var query = OperationalCostSummaryTestData.PeriodQuery(
            "Zone", from: new DateOnly(2026, 10, 1), to: new DateOnly(2026, 10, 31));
        var summary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, query);

        Assert.Multiple(() =>
        {
            Assert.That(summary.Allocated.LaborCost, Is.EqualTo(110m));
            Assert.That(summary.Allocated.TaskCount, Is.EqualTo(2));
            Assert.That(summary.Unallocated!.DirectExpenses, Is.EqualTo(550m));
        });
    }

    [Test]
    public async Task Period_ToolPurchase_UsesVietnamDayBoundaries()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);

        await OperationalCostSummaryTestData.SeedToolPurchaseAsync(
            _factory, o, DateTimeOffset.Parse("2026-09-30T16:59:59Z", CultureInfo.InvariantCulture), 1m);
        await OperationalCostSummaryTestData.SeedToolPurchaseAsync(
            _factory, o, DateTimeOffset.Parse("2026-09-30T17:00:00Z", CultureInfo.InvariantCulture), 10m);
        await OperationalCostSummaryTestData.SeedToolPurchaseAsync(
            _factory, o, DateTimeOffset.Parse("2026-10-31T16:59:59Z", CultureInfo.InvariantCulture), 100m);
        await OperationalCostSummaryTestData.SeedToolPurchaseAsync(
            _factory, o, DateTimeOffset.Parse("2026-10-31T17:00:00Z", CultureInfo.InvariantCulture), 1000m);

        var query = OperationalCostSummaryTestData.PeriodQuery(
            "Zone", from: new DateOnly(2026, 10, 1), to: new DateOnly(2026, 10, 31));
        var summary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, query);

        Assert.Multiple(() =>
        {
            Assert.That(summary.ToolPurchaseSpending, Is.EqualTo(110m));
            Assert.That(summary.ToolPurchaseCount, Is.EqualTo(2));
            Assert.That(summary.HasUnknownToolPurchaseAmount, Is.False);
            Assert.That(summary.Allocated.EstimatedOperationalCost, Is.EqualTo(0m));
        });
    }
}
