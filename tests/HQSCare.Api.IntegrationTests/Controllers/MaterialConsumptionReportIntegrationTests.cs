using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class MaterialConsumptionReportIntegrationTests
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
    public async Task NoConsumption_Returns200WithHasConsumptionFalse()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var empty = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId);
        var (season, stage) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var alpha = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Alpha", 1000m);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Completed,
            OperationalCostSummaryTestData.Day, [new(alpha, 3m, 0m)]);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Verified,
            new DateOnly(2026, 11, 5), [new(alpha, 2m, 1m)]);
        var filtered = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, "fromDate=2026-10-01&toDate=2026-10-31");

        Assert.Multiple(() =>
        {
            foreach (var report in new[] { empty, filtered })
            {
                Assert.That(report.HasConsumption, Is.False);
                Assert.That(report.ItemCount, Is.EqualTo(0));
                Assert.That(report.TaskCount, Is.EqualTo(0));
                Assert.That(report.TotalEstimatedCost, Is.EqualTo(0m));
                Assert.That(report.HasUnknownCostBasis, Is.False);
                Assert.That(report.Rows.Items, Is.Empty);
                Assert.That(report.Rows.Metadata.TotalCount, Is.EqualTo(0));
            }
            Assert.That(filtered.FromDate, Is.EqualTo(new DateOnly(2026, 10, 1)));
            Assert.That(filtered.ToDate, Is.EqualTo(new DateOnly(2026, 10, 31)));
        });
    }

    [Test]
    public async Task RetiredItem_HistoricalConsumptionStillReported()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (season, stage) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var alpha = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Alpha", 1000m);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Verified,
            OperationalCostSummaryTestData.Day, [new(alpha, 3m, 2m)]);
        await MaterialConsumptionTestData.RetireItemAsync(_factory, alpha);
        var report = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId);

        Assert.Multiple(() =>
        {
            Assert.That(report.Rows.Items, Has.Count.EqualTo(1));
            Assert.That(report.Rows.Items[0].InventoryItemId, Is.EqualTo(alpha));
            Assert.That(report.Rows.Items[0].ItemStatus, Is.EqualTo(InventoryItemStatus.Retired));
            Assert.That(report.Rows.Items[0].QuantityUsed, Is.EqualTo(2m));
            Assert.That(report.Rows.Items[0].EstimatedCost, Is.EqualTo(2000m));
        });
    }

    [Test]
    public async Task Rows_PagedByItemNameThenId_TotalsCoverAllRows()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (season, stage) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var charlie = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Charlie", 1000m);
        var alpha = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Alpha", 1000m);
        var bravo = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Bravo", 1000m);
        var delta1 = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Delta", 1000m);
        var delta2 = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Delta", 1000m);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Verified,
            OperationalCostSummaryTestData.Day, [new(charlie, 2m, 1m), new(alpha, 2m, 1m), new(bravo, 2m, 1m), new(delta1, 2m, 1m), new(delta2, 2m, 1m)]);
        var page1 = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, "pageNumber=1&pageSize=2");
        var page2 = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, "pageNumber=2&pageSize=2");
        var page3 = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, "pageNumber=3&pageSize=2");
        var page4 = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, "pageNumber=4&pageSize=2");
        var page2Again = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, "pageNumber=2&pageSize=2");

        Assert.Multiple(() =>
        {
            Assert.That(page1.Rows.Items.Select(r => r.InventoryItemId), Is.EqualTo(new[] { alpha, bravo }));
            Assert.That(page2.Rows.Items[0].ItemName, Is.EqualTo("Charlie"));
            Assert.That(page2.Rows.Items[1].ItemName, Is.EqualTo("Delta"));
            Assert.That(page2.Rows.Items[0].InventoryItemId, Is.EqualTo(charlie));
            Assert.That(page3.Rows.Items[0].ItemName, Is.EqualTo("Delta"));
            Assert.That(page2.Rows.Items[1].InventoryItemId, Is.Not.EqualTo(page3.Rows.Items[0].InventoryItemId));
            Assert.That(new[] { page2.Rows.Items[1].InventoryItemId, page3.Rows.Items[0].InventoryItemId }, Is.EquivalentTo((Guid[])[delta1, delta2]));
            Assert.That(page2Again.Rows.Items.Select(r => r.InventoryItemId), Is.EqualTo(page2.Rows.Items.Select(r => r.InventoryItemId)));
            Assert.That(page4.Rows.Items, Is.Empty);
            foreach (var report in new[] { page1, page2, page3, page4, page2Again })
            {
                Assert.That(report.Rows.Metadata.TotalCount, Is.EqualTo(5));
                Assert.That(report.Rows.Metadata.TotalPages, Is.EqualTo(3));
                Assert.That(report.ItemCount, Is.EqualTo(5));
                Assert.That(report.TaskCount, Is.EqualTo(1));
                Assert.That(report.TotalEstimatedCost, Is.EqualTo(5000m));
            }
        });
    }

    [Test]
    public async Task Totals_MatchOperationalCostSummaryConsumableCost()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (season, stage) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var zoneB = await OperationalCostSummaryTestData.SeedExtraZoneAsync(_factory, o.OrchardId, "Zone B");
        var (seasonB, stageB) = await OperationalCostSummaryTestData.SeedSubsequentSeasonAsync(_factory, o, zoneId: zoneB);
        var alpha = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Alpha", 40000m);
        var beta = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, o.OrchardId, o.UnitId, "Beta", null);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, season, stage, CareTaskTargetScope.Zone, CareTaskStatus.Verified,
            OperationalCostSummaryTestData.Day, [new(alpha, 3m, 2.5m), new(beta, 2m, 1.5m)]);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, o, ownerId, seasonB, stageB, CareTaskTargetScope.Zone, CareTaskStatus.Verified,
            OperationalCostSummaryTestData.Day, [new(alpha, 2m, 1.25m)], zoneId: zoneB);
        await OperationalCostSummaryTestData.SeedTaskAsync(_factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Verified,
            OperationalCostSummaryTestData.Day, materials: [new MaterialUse(1m, 3m, 7000m)]);
        const string period = "fromDate=2026-10-01&toDate=2026-10-31";
        var all = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, period);
        var seasonReport = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, $"{period}&cropSeasonId={season}");
        var zoneReport = await MaterialConsumptionTestData.GetReportAsync(client, o.OrchardId, $"{period}&zoneId={zoneB}");
        var zoneSummary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("Zone"));
        var seasonSummary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("CropSeason"));
        var taskSummary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("Task"));
        var targetSeasonSummary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("CropSeason", targetId: season));
        var targetZoneSummary = await OperationalCostSummaryTestData.GetSummaryAsync(client, o.OrchardId, OperationalCostSummaryTestData.PeriodQuery("Zone", targetId: zoneB));

        Assert.Multiple(() =>
        {
            foreach (var summary in new[] { zoneSummary, seasonSummary, taskSummary })
            {
                Assert.That(summary.Unallocated, Is.Not.Null);
                Assert.That(all.TotalEstimatedCost, Is.EqualTo(summary.Allocated.ConsumableCost + summary.Unallocated!.ConsumableCost));
                Assert.That(all.HasUnknownCostBasis, Is.EqualTo(summary.Allocated.HasUnknownConsumableCost || summary.Unallocated.HasUnknownConsumableCost));
            }
            Assert.That(all.TotalEstimatedCost, Is.EqualTo(171000m));
            Assert.That(all.HasUnknownCostBasis, Is.True);
            Assert.That(targetSeasonSummary.Rows.Items, Has.Count.EqualTo(1));
            Assert.That(seasonReport.TotalEstimatedCost, Is.EqualTo(targetSeasonSummary.Rows.Items[0].ConsumableCost));
            Assert.That(seasonReport.HasUnknownCostBasis, Is.EqualTo(targetSeasonSummary.Rows.Items[0].HasUnknownConsumableCost));
            Assert.That(seasonReport.TotalEstimatedCost, Is.EqualTo(100000m));
            Assert.That(seasonReport.HasUnknownCostBasis, Is.True);
            Assert.That(targetZoneSummary.Rows.Items, Has.Count.EqualTo(1));
            Assert.That(zoneReport.TotalEstimatedCost, Is.EqualTo(targetZoneSummary.Rows.Items[0].ConsumableCost));
            Assert.That(zoneReport.HasUnknownCostBasis, Is.EqualTo(targetZoneSummary.Rows.Items[0].HasUnknownConsumableCost));
            Assert.That(zoneReport.TotalEstimatedCost, Is.EqualTo(50000m));
            Assert.That(zoneReport.HasUnknownCostBasis, Is.False);
        });
    }

    [Test]
    public async Task Report_ExcludesConsumptionOfOtherOrchards()
    {
        var (clientA, ownerA) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var orchardA = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerA);
        var (seasonA, stageA) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, orchardA);
        var alpha = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, orchardA.OrchardId, orchardA.UnitId, "Alpha", 1000m);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, orchardA, ownerA, seasonA, stageA, CareTaskTargetScope.Zone, CareTaskStatus.Verified,
            OperationalCostSummaryTestData.Day, [new(alpha, 3m, 2m)]);
        var (clientB, ownerB) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var orchardB = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerB);
        var (seasonB, stageB) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, orchardB);
        var beta = await MaterialConsumptionTestData.SeedMaterialAsync(_factory, orchardB.OrchardId, orchardB.UnitId, "Beta", 1000m);
        await MaterialConsumptionTestData.SeedSeasonTaskAsync(_factory, orchardB, ownerB, seasonB, stageB, CareTaskTargetScope.Zone, CareTaskStatus.Verified,
            OperationalCostSummaryTestData.Day, [new(beta, 10m, 9m)]);
        var reportA = await MaterialConsumptionTestData.GetReportAsync(clientA, orchardA.OrchardId);
        var reportB = await MaterialConsumptionTestData.GetReportAsync(clientB, orchardB.OrchardId);

        Assert.Multiple(() =>
        {
            Assert.That(reportA.Rows.Items, Has.Count.EqualTo(1));
            Assert.That(reportA.Rows.Items[0].InventoryItemId, Is.EqualTo(alpha));
            Assert.That(reportA.Rows.Items[0].QuantityUsed, Is.EqualTo(2m));
            Assert.That(reportB.Rows.Items, Has.Count.EqualTo(1));
            Assert.That(reportB.Rows.Items[0].InventoryItemId, Is.EqualTo(beta));
            Assert.That(reportB.Rows.Items[0].QuantityUsed, Is.EqualTo(9m));
        });
    }
}
