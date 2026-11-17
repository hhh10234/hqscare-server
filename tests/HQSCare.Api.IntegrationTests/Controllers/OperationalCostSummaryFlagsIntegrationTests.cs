using System.Globalization;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class OperationalCostSummaryFlagsIntegrationTests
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
    public async Task ToolPurchase_ShownSeparately_NotInEstimatedCost()
    {
        var (client1, owner1Id) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o1 = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, owner1Id);

        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o1, owner1Id, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            OperationalCostSummaryTestData.Day, laborCost: 1000m);
        await OperationalCostSummaryTestData.SeedToolPurchaseAsync(
            _factory, o1, DateTimeOffset.Parse("2026-10-15T03:00:00Z", CultureInfo.InvariantCulture), 500000m);

        var query1 = OperationalCostSummaryTestData.PeriodQuery("Zone");
        var summary1 = await OperationalCostSummaryTestData.GetSummaryAsync(client1, o1.OrchardId, query1);

        var (client2, owner2Id) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o2 = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, owner2Id);

        await OperationalCostSummaryTestData.SeedToolPurchaseAsync(
            _factory, o2, DateTimeOffset.Parse("2026-10-15T03:00:00Z", CultureInfo.InvariantCulture), 7000m);

        var query2 = OperationalCostSummaryTestData.PeriodQuery("Zone");
        var summary2 = await OperationalCostSummaryTestData.GetSummaryAsync(client2, o2.OrchardId, query2);

        Assert.Multiple(() =>
        {
            Assert.That(summary1.Allocated.EstimatedOperationalCost, Is.EqualTo(1000m));
            Assert.That(summary1.ToolPurchaseSpending, Is.EqualTo(500000m));
            Assert.That(summary1.ToolPurchaseCount, Is.EqualTo(1));

            Assert.That(summary2.HasCostData, Is.False);
            Assert.That(summary2.Rows.Items, Is.Empty);
            Assert.That(summary2.ToolPurchaseSpending, Is.EqualTo(7000m));
        });
    }

    [Test]
    public async Task ToolPurchase_UnknownAmount_ReturnsNullSpendingWithFlag()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);

        await OperationalCostSummaryTestData.SeedToolPurchaseAsync(
            _factory, o, DateTimeOffset.Parse("2026-10-15T03:00:00Z", CultureInfo.InvariantCulture), 3000m);
        await OperationalCostSummaryTestData.SeedToolPurchaseAsync(
            _factory, o, DateTimeOffset.Parse("2026-10-16T03:00:00Z", CultureInfo.InvariantCulture), 1000m, unknownAmount: true);

        var query = OperationalCostSummaryTestData.PeriodQuery("Zone");
        var summary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, query);

        Assert.Multiple(() =>
        {
            Assert.That(summary.ToolPurchaseSpending, Is.Null);
            Assert.That(summary.HasUnknownToolPurchaseAmount, Is.True);
            Assert.That(summary.ToolPurchaseCount, Is.EqualTo(2));
        });
    }

    [Test]
    public async Task Consumption_WithoutCostBasis_EstimateNullWithUnknownFlag()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (seasonId, stageId) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);

        var materials = new[]
        {
            new MaterialUse(2m, 2m, 10000m),
            new MaterialUse(3m, 3m, null)
        };

        var taskId = await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Verified,
            OperationalCostSummaryTestData.Day, seasonId, stageId, laborCost: 1000m, materials: materials);

        var taskSummary = await OperationalCostSummaryTestData.GetSummaryAsync(
            client, o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("Task"));
        var zoneSummary = await OperationalCostSummaryTestData.GetSummaryAsync(
            client, o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("Zone"));

        Assert.Multiple(() =>
        {
            Assert.That(taskSummary.Rows.Items, Has.Count.EqualTo(1));
            var row = taskSummary.Rows.Items[0];
            Assert.That(row.TargetId, Is.EqualTo(taskId));
            Assert.That(row.ConsumableCost, Is.EqualTo(20000m));
            Assert.That(row.HasUnknownConsumableCost, Is.True);
            Assert.That(row.EstimatedOperationalCost, Is.Null);
            Assert.That(row.LaborCost, Is.EqualTo(1000m));

            Assert.That(taskSummary.Allocated.ConsumableCost, Is.EqualTo(20000m));
            Assert.That(taskSummary.Allocated.HasUnknownConsumableCost, Is.True);
            Assert.That(taskSummary.Allocated.EstimatedOperationalCost, Is.Null);
            Assert.That(taskSummary.Allocated.LaborCost, Is.EqualTo(1000m));

            Assert.That(zoneSummary.Allocated.EstimatedOperationalCost, Is.Null);
        });
    }

    [Test]
    public async Task Labor_NullVsZero_UnrecordedCountedEstimateUsesRecorded()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);

        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            OperationalCostSummaryTestData.Day, laborCost: null);
        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            OperationalCostSummaryTestData.Day, laborCost: 0m);
        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            OperationalCostSummaryTestData.Day, laborCost: 5000m);

        var query = OperationalCostSummaryTestData.PeriodQuery("Zone");
        var summary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, query);

        Assert.Multiple(() =>
        {
            Assert.That(summary.Rows.Items, Has.Count.EqualTo(1));
            var row = summary.Rows.Items[0];
            Assert.That(row.LaborCost, Is.EqualTo(5000m));
            Assert.That(row.TaskCount, Is.EqualTo(3));
            Assert.That(row.UnrecordedLaborTaskCount, Is.EqualTo(1));
            Assert.That(row.HasUnrecordedLaborCost, Is.True);
            Assert.That(row.EstimatedOperationalCost, Is.EqualTo(5000m));
        });
    }

    [Test]
    public async Task LegacyExpense_InconsistentLinks_FlaggedAndExcluded()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);

        var zone2Id = await OperationalCostSummaryTestData.SeedExtraZoneAsync(_factory, o.OrchardId, "Zone 2 Extra");
        var (s1, stage1) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o, zoneId: o.ZoneId);
        var (s2, _) = await OperationalCostSummaryTestData.SeedSubsequentSeasonAsync(_factory, o, zoneId: zone2Id);

        var taskId = await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            OperationalCostSummaryTestData.Day, seasonId: s1, stageId: stage1, laborCost: 1000m);

        var expenseX = await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 40000m,
            ExpenseCategory.Transport, taskId: taskId);
        await OperationalCostSummaryTestData.ForceExpenseLinksAsync(
            _factory, expenseX, taskId: taskId, zoneId: null, seasonId: s2);

        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 5000m,
            ExpenseCategory.Transport, seasonId: s1);

        var seasonQuery = OperationalCostSummaryTestData.PeriodQuery("CropSeason");
        var seasonSummary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, seasonQuery);

        var taskQuery = OperationalCostSummaryTestData.PeriodQuery("Task");
        var taskSummary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, taskQuery);

        Assert.Multiple(() =>
        {
            // CropSeason scope
            var rowS1 = seasonSummary.Rows.Items.FirstOrDefault(x => x.CropSeasonId == s1);
            Assert.That(rowS1, Is.Not.Null, "Row for S1 must exist");
            Assert.That(rowS1!.HasInconsistentAttribution, Is.True);
            Assert.That(rowS1.EstimatedOperationalCost, Is.Null);
            Assert.That(rowS1.DirectExpenses, Is.EqualTo(5000m));
            Assert.That(rowS1.LaborCost, Is.EqualTo(1000m));

            var rowS2 = seasonSummary.Rows.Items.FirstOrDefault(x => x.CropSeasonId == s2);
            Assert.That(rowS2, Is.Not.Null, "Row for S2 must exist");
            Assert.That(rowS2!.HasInconsistentAttribution, Is.True);
            Assert.That(rowS2.DirectExpenses, Is.EqualTo(0m));

            Assert.That(seasonSummary.Allocated.DirectExpenses, Is.EqualTo(5000m));
            Assert.That(seasonSummary.Allocated.HasInconsistentAttribution, Is.True);
            Assert.That(seasonSummary.Unallocated, Is.Not.Null);
            Assert.That(seasonSummary.Unallocated!.DirectExpenses, Is.EqualTo(0m));
            Assert.That(seasonSummary.DirectExpensesByCategory.Sum(x => x.Amount), Is.EqualTo(5000m));

            // Task scope
            var rowT = taskSummary.Rows.Items.FirstOrDefault(x => x.TargetId == taskId);
            Assert.That(rowT, Is.Not.Null, "Row for Task T must exist");
            Assert.That(rowT!.HasInconsistentAttribution, Is.True);
            Assert.That(rowT.DirectExpenses, Is.EqualTo(0m));
        });
    }

    [Test]
    public async Task LegacyExpense_ConsistentLinks_CountedOnce()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (seasonId, stageId) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);

        var taskId = await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            OperationalCostSummaryTestData.Day, seasonId, stageId, laborCost: 0m);

        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 25000m,
            taskId: taskId, zoneId: o.ZoneId, seasonId: seasonId);

        foreach (var scope in (string[])["Task", "Zone", "CropSeason"])
        {
            var query = OperationalCostSummaryTestData.PeriodQuery(scope);
            var summary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, query);

            Assert.Multiple(() =>
            {
                Assert.That(summary.Rows.Items, Has.Count.EqualTo(1), $"{scope} Rows count");
                var row = summary.Rows.Items[0];
                Assert.That(row.DirectExpenses, Is.EqualTo(25000m), $"{scope} Row DirectExpenses");
                Assert.That(row.HasInconsistentAttribution, Is.False, $"{scope} Row HasInconsistentAttribution");
                Assert.That(summary.Allocated.DirectExpenses, Is.EqualTo(25000m), $"{scope} Allocated DirectExpenses");
                Assert.That(summary.Allocated.HasInconsistentAttribution, Is.False, $"{scope} Allocated HasInconsistentAttribution");
                Assert.That(summary.Unallocated, Is.Not.Null, $"{scope} Unallocated not null");
                Assert.That(summary.Unallocated!.DirectExpenses, Is.EqualTo(0m), $"{scope} Unallocated DirectExpenses");
            });
        }
    }

    [Test]
    public async Task NoCostInPeriod_Returns200WithHasCostDataFalse()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);

        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            new DateOnly(2026, 9, 15), laborCost: 1000m);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, new DateOnly(2026, 11, 20), 2000m);

        foreach (var scope in (string[])["Task", "Zone", "CropSeason"])
        {
            var query = OperationalCostSummaryTestData.PeriodQuery(scope);
            var summary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, query);

            Assert.Multiple(() =>
            {
                Assert.That(summary.HasCostData, Is.False, $"{scope} HasCostData");
                Assert.That(summary.Rows.Items, Is.Empty, $"{scope} Rows.Items");
                Assert.That(summary.Rows.Metadata.TotalCount, Is.EqualTo(0), $"{scope} TotalCount");

                Assert.That(summary.Allocated.ConsumableCost, Is.EqualTo(0m));
                Assert.That(summary.Allocated.LaborCost, Is.EqualTo(0m));
                Assert.That(summary.Allocated.DirectExpenses, Is.EqualTo(0m));
                Assert.That(summary.Allocated.EstimatedOperationalCost, Is.EqualTo(0m));
                Assert.That(summary.Allocated.TaskCount, Is.EqualTo(0));
                Assert.That(summary.Allocated.UnrecordedLaborTaskCount, Is.EqualTo(0));
                Assert.That(summary.Allocated.HasUnknownConsumableCost, Is.False);
                Assert.That(summary.Allocated.HasUnrecordedLaborCost, Is.False);
                Assert.That(summary.Allocated.HasInconsistentAttribution, Is.False);

                Assert.That(summary.Unallocated, Is.Not.Null);
                Assert.That(summary.Unallocated!.ConsumableCost, Is.EqualTo(0m));
                Assert.That(summary.Unallocated!.LaborCost, Is.EqualTo(0m));
                Assert.That(summary.Unallocated!.DirectExpenses, Is.EqualTo(0m));
                Assert.That(summary.Unallocated!.EstimatedOperationalCost, Is.EqualTo(0m));
                Assert.That(summary.Unallocated!.TaskCount, Is.EqualTo(0));
                Assert.That(summary.Unallocated!.UnrecordedLaborTaskCount, Is.EqualTo(0));
                Assert.That(summary.Unallocated!.HasUnknownConsumableCost, Is.False);
                Assert.That(summary.Unallocated!.HasUnrecordedLaborCost, Is.False);
                Assert.That(summary.Unallocated!.HasInconsistentAttribution, Is.False);

                Assert.That(summary.DirectExpensesByCategory, Has.Count.EqualTo(4));
                Assert.That(summary.DirectExpensesByCategory.All(c => c.Amount == 0m), Is.True);
            });
        }
    }

    [Test]
    public async Task TargetId_EachScope_ReturnsSingleRowAndNullUnallocated()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (seasonId, stageId) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var zone2Id = await OperationalCostSummaryTestData.SeedExtraZoneAsync(_factory, o.OrchardId, "Zone 2 Extra");

        var taskId = await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            OperationalCostSummaryTestData.Day, seasonId, stageId, laborCost: 3000m);

        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 4000m, zoneId: zone2Id);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 500m);

        var taskSummary = await OperationalCostSummaryTestData.GetSummaryAsync(
            client, o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("Task", targetId: taskId));
        var zone1Summary = await OperationalCostSummaryTestData.GetSummaryAsync(
            client, o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("Zone", targetId: o.ZoneId));
        var zone2Summary = await OperationalCostSummaryTestData.GetSummaryAsync(
            client, o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("Zone", targetId: zone2Id));
        var seasonSummary = await OperationalCostSummaryTestData.GetSummaryAsync(
            client, o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("CropSeason", targetId: seasonId));

        var (s3Id, _) = await OperationalCostSummaryTestData.SeedSubsequentSeasonAsync(_factory, o, zoneId: zone2Id);
        var s3Summary = await OperationalCostSummaryTestData.GetSummaryAsync(
            client, o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("CropSeason", targetId: s3Id));

        Assert.Multiple(() =>
        {
            // scope=Task&targetId=T
            Assert.That(taskSummary.Rows.Items, Has.Count.EqualTo(1));
            Assert.That(taskSummary.Rows.Items[0].TargetId, Is.EqualTo(taskId));
            Assert.That(taskSummary.Rows.Items[0].LaborCost, Is.EqualTo(3000m));
            Assert.That(taskSummary.Unallocated, Is.Null);
            Assert.That(taskSummary.Allocated.LaborCost, Is.EqualTo(3000m));

            // scope=Zone&targetId=zone1
            Assert.That(zone1Summary.Rows.Items, Has.Count.EqualTo(1));
            Assert.That(zone1Summary.Rows.Items[0].ZoneId, Is.EqualTo(o.ZoneId));
            Assert.That(zone1Summary.Rows.Items[0].LaborCost, Is.EqualTo(3000m));
            Assert.That(zone1Summary.Allocated.DirectExpenses, Is.EqualTo(0m));
            Assert.That(zone1Summary.Unallocated, Is.Null);

            // scope=Zone&targetId=zone2
            Assert.That(zone2Summary.Rows.Items, Has.Count.EqualTo(1));
            Assert.That(zone2Summary.Rows.Items[0].ZoneId, Is.EqualTo(zone2Id));
            Assert.That(zone2Summary.Rows.Items[0].DirectExpenses, Is.EqualTo(4000m));
            Assert.That(zone2Summary.Unallocated, Is.Null);

            // scope=CropSeason&targetId=S
            Assert.That(seasonSummary.Rows.Items, Has.Count.EqualTo(1));
            Assert.That(seasonSummary.Rows.Items[0].CropSeasonId, Is.EqualTo(seasonId));
            Assert.That(seasonSummary.Rows.Items[0].LaborCost, Is.EqualTo(3000m));
            Assert.That(seasonSummary.Unallocated, Is.Null);

            // scope=CropSeason&targetId=S3
            Assert.That(s3Summary.Rows.Items, Is.Empty);
            Assert.That(s3Summary.HasCostData, Is.False);
            Assert.That(s3Summary.Unallocated, Is.Null);
        });
    }

    [Test]
    public async Task Rows_Paged_TotalsCoverAllRows()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);

        var d1 = new DateOnly(2026, 10, 5);
        var d2 = new DateOnly(2026, 10, 10);
        var d3 = new DateOnly(2026, 10, 20);

        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed, d1, laborCost: 1m);
        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed, d2, laborCost: 2m);
        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed, d3, laborCost: 3m);

        var page1Query = OperationalCostSummaryTestData.PeriodQuery("Task", size: 2);
        var page1Summary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, page1Query);

        var page2Query = OperationalCostSummaryTestData.PeriodQuery("Task", page: 2, size: 2);
        var page2Summary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, page2Query);

        Assert.Multiple(() =>
        {
            // Page 1
            Assert.That(page1Summary.Rows.Items, Has.Count.EqualTo(2));
            Assert.That(page1Summary.Rows.Items[0].ExecutionDate, Is.EqualTo(d3));
            Assert.That(page1Summary.Rows.Items[1].ExecutionDate, Is.EqualTo(d2));
            Assert.That(page1Summary.Rows.Metadata.TotalCount, Is.EqualTo(3));
            Assert.That(page1Summary.Rows.Metadata.TotalPages, Is.EqualTo(2));
            Assert.That(page1Summary.Rows.Metadata.HasNextPage, Is.True);
            Assert.That(page1Summary.Allocated.LaborCost, Is.EqualTo(6m));

            // Page 2
            Assert.That(page2Summary.Rows.Items, Has.Count.EqualTo(1));
            Assert.That(page2Summary.Rows.Items[0].ExecutionDate, Is.EqualTo(d1));
            Assert.That(page2Summary.Allocated.LaborCost, Is.EqualTo(6m));
        });
    }

    [Test]
    public async Task DirectExpensesByCategory_SumsPerCategory()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);

        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 100m, ExpenseCategory.Transport);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 200m, ExpenseCategory.Transport);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 300m, ExpenseCategory.ExternalService);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 400m, ExpenseCategory.EquipmentRental);

        var query = OperationalCostSummaryTestData.PeriodQuery("Zone");
        var summary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, query);

        Assert.Multiple(() =>
        {
            Assert.That(summary.DirectExpensesByCategory, Has.Count.EqualTo(4));
            Assert.That(summary.DirectExpensesByCategory[0].Category, Is.EqualTo(ExpenseCategory.Transport));
            Assert.That(summary.DirectExpensesByCategory[0].Amount, Is.EqualTo(300m));
            Assert.That(summary.DirectExpensesByCategory[1].Category, Is.EqualTo(ExpenseCategory.ExternalService));
            Assert.That(summary.DirectExpensesByCategory[1].Amount, Is.EqualTo(300m));
            Assert.That(summary.DirectExpensesByCategory[2].Category, Is.EqualTo(ExpenseCategory.EquipmentRental));
            Assert.That(summary.DirectExpensesByCategory[2].Amount, Is.EqualTo(400m));
            Assert.That(summary.DirectExpensesByCategory[3].Category, Is.EqualTo(ExpenseCategory.Other));
            Assert.That(summary.DirectExpensesByCategory[3].Amount, Is.EqualTo(0m));
        });
    }

    [Test]
    public async Task ActiveSeason_MatchesOrchardOperationalDashboard()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(
            _factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (seasonId, stageId) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);

        var taskA = await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Verified,
            OperationalCostSummaryTestData.Day, seasonId, stageId, laborCost: 7000m,
            materials: [new MaterialUse(4m, 3m, 2500m)]);

        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            OperationalCostSummaryTestData.Day, seasonId, stageId, laborCost: null);

        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Scheduled,
            OperationalCostSummaryTestData.Day, seasonId, stageId,
            materials: [new MaterialUse(5m, 0m, 9999m)]);

        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 12000m, seasonId: seasonId);
        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, OperationalCostSummaryTestData.Day, 3000m, taskId: taskA);

        var query = OperationalCostSummaryTestData.PeriodQuery(
            "CropSeason",
            from: new DateOnly(2000, 1, 1),
            to: new DateOnly(2100, 12, 31),
            targetId: seasonId);
        var summary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, query);
        var dashboard = await OperationalCostSummaryTestData.GetDashboardAsync(client);

        Assert.Multiple(() =>
        {
            Assert.That(summary.Rows.Items, Has.Count.EqualTo(1));
            var row = summary.Rows.Items[0];
            Assert.That(row.CropSeasonId, Is.EqualTo(seasonId));
            Assert.That(row.ConsumableCost, Is.EqualTo(7500m));
            Assert.That(row.LaborCost, Is.EqualTo(7000m));
            Assert.That(row.DirectExpenses, Is.EqualTo(15000m));
            Assert.That(row.EstimatedOperationalCost, Is.EqualTo(29500m));
            Assert.That(row.UnrecordedLaborTaskCount, Is.EqualTo(1));
            Assert.That(row.HasUnrecordedLaborCost, Is.True);
            Assert.That(row.HasUnknownConsumableCost, Is.False);

            var dashboardSeason = dashboard.CurrentSeasons.Items.Single(x => x.CropSeasonId == seasonId);
            Assert.That(dashboardSeason.TotalVerifiedConsumableCost, Is.EqualTo(row.ConsumableCost));
            Assert.That(dashboardSeason.TotalRecordedLaborCost, Is.EqualTo(row.LaborCost));
            Assert.That(dashboardSeason.TotalDirectExpenses, Is.EqualTo(row.DirectExpenses));
            Assert.That(dashboardSeason.EstimatedOperationalCost, Is.EqualTo(row.EstimatedOperationalCost));
            Assert.That(dashboardSeason.UnrecordedLaborTasksCount, Is.EqualTo(row.UnrecordedLaborTaskCount));
            Assert.That(dashboardSeason.HasUnrecordedLaborCost, Is.EqualTo(row.HasUnrecordedLaborCost));
            Assert.That(dashboardSeason.HasUnknownCost, Is.EqualTo(row.HasUnknownConsumableCost));
        });
    }
}
