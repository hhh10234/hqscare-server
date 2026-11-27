using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class CropSeasonResultsIntegrationTests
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
    public async Task GetResults_ActiveSeasonWithoutHarvest_ShouldReturnProvisionalWithoutHarvest()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (seasonId, _) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var today = PlantSpatialSeeder.VietnamToday();

        var result = await CropSeasonResultsTestData.GetResultsAsync(client, seasonId);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(CropSeasonStatus.Active));
            Assert.That(result.IsProvisional, Is.True);
            Assert.That(result.HasHarvest, Is.False);
            Assert.That(result.EndDate, Is.Null);
            Assert.That(result.AsOfDate, Is.EqualTo(today));

            Assert.That(result.Yield.HarvestRecordCount, Is.EqualTo(0));
            Assert.That(result.Yield.TotalYieldKg, Is.EqualTo(0m));
            Assert.That(result.Yield.GradedQuantityKg, Is.EqualTo(0m));
            Assert.That(result.Yield.EstimatedDiscardedQuantityKg, Is.EqualTo(0m));
            Assert.That(result.Yield.UngradedQuantityKg, Is.EqualTo(0m));
            Assert.That(result.Yield.Grades, Has.Count.EqualTo(0));

            Assert.That(result.Financials.RecordedRevenue, Is.EqualTo(0m));
            Assert.That(result.Financials.RevenueTransactionCount, Is.EqualTo(0));
            Assert.That(result.Financials.VerifiedConsumableCost, Is.EqualTo(0m));
            Assert.That(result.Financials.HasUnknownConsumableCost, Is.False);
            Assert.That(result.Financials.RecordedLaborCost, Is.EqualTo(0m));
            Assert.That(result.Financials.UnrecordedLaborTaskCount, Is.EqualTo(0));
            Assert.That(result.Financials.HasUnrecordedLaborCost, Is.False);
            Assert.That(result.Financials.DirectExpenses, Is.EqualTo(0m));
            Assert.That(result.Financials.HasInconsistentCostAttribution, Is.False);
            Assert.That(result.Financials.EstimatedOperationalCost, Is.EqualTo(0m));
            Assert.That(result.Financials.EstimatedMargin, Is.EqualTo(0m));

            Assert.That(result.ToolPurchaseSpending.PeriodFrom, Is.EqualTo(today.AddDays(-60)));
            Assert.That(result.ToolPurchaseSpending.PeriodTo, Is.EqualTo(today));
            Assert.That(result.ToolPurchaseSpending.PurchaseCount, Is.EqualTo(0));
            Assert.That(result.ToolPurchaseSpending.Amount, Is.EqualTo(0m));
            Assert.That(result.ToolPurchaseSpending.HasUnknownAmount, Is.False);
        });
    }

    [Test]
    public async Task GetResults_SeasonWithHarvestRevenueAndCosts_ShouldReturnExpectedFigures()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (seasonId, stageId) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var today = PlantSpatialSeeder.VietnamToday();

        var gradeA = await HarvestGradeTestData.SeedGradeAsync(_factory, o.OrchardId, o.VarietyId, "Grade A", 1);
        var gradeB = await HarvestGradeTestData.SeedGradeAsync(_factory, o.OrchardId, o.VarietyId, "Grade B", 2);
        await HarvestGradeTestData.SeedGradeAsync(_factory, o.OrchardId, o.VarietyId, "Grade C", 3);

        await CropSeasonResultsTestData.SeedHarvestAsync(
            _factory, seasonId, "KG", 100m, today.AddDays(-10), discardedKg: 10m, [(gradeA, 40m), (gradeB, 30m)]);

        await CropSeasonResultsTestData.SeedHarvestAsync(
            _factory, seasonId, "TA", 1.5m, today.AddDays(-8), discardedKg: null, [(gradeA, 100m)]);

        await HarvestRecordTestData.RetireGradeAsync(_factory, gradeB);

        await CropSeasonResultsTestData.SeedRevenueAsync(_factory, seasonId, 1000000m, today.AddDays(-7));
        await CropSeasonResultsTestData.SeedRevenueAsync(_factory, seasonId, 250000.50m, today.AddDays(-6));

        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Verified, today.AddDays(-5),
            seasonId: seasonId, stageId: stageId, laborCost: 200000m,
            materials: [new MaterialUse(2m, 1.5m, 1234.5678m)]);

        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed, today.AddDays(-5),
            seasonId: seasonId, stageId: stageId, laborCost: 50000m);

        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed, today.AddDays(-5),
            seasonId: seasonId, stageId: stageId, laborCost: null);

        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, today.AddDays(-4), 300000m, seasonId: seasonId);

        await OperationalCostSummaryTestData.SeedToolPurchaseAsync(
            _factory, o, CropSeasonResultsTestData.VietnamMorning(today.AddDays(-5)), 500000m);

        await OperationalCostSummaryTestData.SeedToolPurchaseAsync(
            _factory, o, CropSeasonResultsTestData.VietnamMorning(today.AddDays(-65)), 99999m);

        var result = await CropSeasonResultsTestData.GetResultsAsync(client, seasonId);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsProvisional, Is.True);
            Assert.That(result.HasHarvest, Is.True);

            Assert.That(result.Yield.HarvestRecordCount, Is.EqualTo(2));
            Assert.That(result.Yield.TotalYieldKg, Is.EqualTo(250m));
            Assert.That(result.Yield.GradedQuantityKg, Is.EqualTo(170m));
            Assert.That(result.Yield.EstimatedDiscardedQuantityKg, Is.EqualTo(10m));
            Assert.That(result.Yield.UngradedQuantityKg, Is.EqualTo(70m));

            Assert.That(result.Yield.Grades, Has.Count.EqualTo(2));
            var ga = result.Yield.Grades[0];
            Assert.That(ga.HarvestGradeId, Is.EqualTo(gradeA));
            Assert.That(ga.GradeName, Is.EqualTo("Grade A"));
            Assert.That(ga.GradeOrder, Is.EqualTo(1));
            Assert.That(ga.GradeStatus, Is.EqualTo(HarvestGradeStatus.Active));
            Assert.That(ga.QuantityKg, Is.EqualTo(140m));
            Assert.That(ga.PercentageOfTotalYield, Is.EqualTo(56.00m));

            var gb = result.Yield.Grades[1];
            Assert.That(gb.HarvestGradeId, Is.EqualTo(gradeB));
            Assert.That(gb.GradeName, Is.EqualTo("Grade B"));
            Assert.That(gb.GradeOrder, Is.EqualTo(2));
            Assert.That(gb.GradeStatus, Is.EqualTo(HarvestGradeStatus.Retired));
            Assert.That(gb.QuantityKg, Is.EqualTo(30m));
            Assert.That(gb.PercentageOfTotalYield, Is.EqualTo(12.00m));

            Assert.That(result.Financials.RecordedRevenue, Is.EqualTo(1250000.50m));
            Assert.That(result.Financials.RevenueTransactionCount, Is.EqualTo(2));
            Assert.That(result.Financials.VerifiedConsumableCost, Is.EqualTo(1851.85m));
            Assert.That(result.Financials.HasUnknownConsumableCost, Is.False);
            Assert.That(result.Financials.RecordedLaborCost, Is.EqualTo(250000m));
            Assert.That(result.Financials.UnrecordedLaborTaskCount, Is.EqualTo(1));
            Assert.That(result.Financials.HasUnrecordedLaborCost, Is.True);
            Assert.That(result.Financials.DirectExpenses, Is.EqualTo(300000m));
            Assert.That(result.Financials.HasInconsistentCostAttribution, Is.False);
            Assert.That(result.Financials.EstimatedOperationalCost, Is.EqualTo(551851.85m));
            Assert.That(result.Financials.EstimatedMargin, Is.EqualTo(698148.65m));

            Assert.That(result.ToolPurchaseSpending.PurchaseCount, Is.EqualTo(1));
            Assert.That(result.ToolPurchaseSpending.Amount, Is.EqualTo(500000m));
            Assert.That(result.ToolPurchaseSpending.HasUnknownAmount, Is.False);
            Assert.That(result.ToolPurchaseSpending.PeriodFrom, Is.EqualTo(today.AddDays(-60)));
            Assert.That(result.ToolPurchaseSpending.PeriodTo, Is.EqualTo(today));
        });
    }

    [Test]
    public async Task GetResults_ClosedSeason_ShouldNotBeProvisional_AndStopToolPeriodAtEndDate()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (seasonId, _) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var today = PlantSpatialSeeder.VietnamToday();

        await OperationalCostSummaryTestData.SeedToolPurchaseAsync(
            _factory, o, CropSeasonResultsTestData.VietnamMorning(today.AddDays(-30)), 120000m);
        await OperationalCostSummaryTestData.SeedToolPurchaseAsync(
            _factory, o, CropSeasonResultsTestData.VietnamMorning(today.AddDays(-10)), 80000m);

        await CropSeasonResultsTestData.CloseSeasonAsync(_factory, seasonId, today.AddDays(-20));

        var result = await CropSeasonResultsTestData.GetResultsAsync(client, seasonId);

        Assert.Multiple(() =>
        {
            Assert.That(result.Status, Is.EqualTo(CropSeasonStatus.Closed));
            Assert.That(result.IsProvisional, Is.False);
            Assert.That(result.EndDate, Is.EqualTo(today.AddDays(-20)));
            Assert.That(result.ToolPurchaseSpending.PeriodTo, Is.EqualTo(today.AddDays(-20)));
            Assert.That(result.ToolPurchaseSpending.PurchaseCount, Is.EqualTo(1));
            Assert.That(result.ToolPurchaseSpending.Amount, Is.EqualTo(120000m));
        });
    }

    [Test]
    public async Task GetResults_UnknownConsumableCost_ShouldReturnNullCostAndMargin()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (seasonId, stageId) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var today = PlantSpatialSeeder.VietnamToday();

        await CropSeasonResultsTestData.SeedRevenueAsync(_factory, seasonId, 500000m, today.AddDays(-7));

        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Verified, today.AddDays(-5),
            seasonId: seasonId, stageId: stageId, laborCost: 100000m,
            materials: [new MaterialUse(2m, 1m, null)]);

        var result = await CropSeasonResultsTestData.GetResultsAsync(client, seasonId);

        Assert.Multiple(() =>
        {
            Assert.That(result.Financials.HasUnknownConsumableCost, Is.True);
            Assert.That(result.Financials.EstimatedOperationalCost, Is.Null);
            Assert.That(result.Financials.EstimatedMargin, Is.Null);
            Assert.That(result.Financials.RecordedRevenue, Is.EqualTo(500000m));
            Assert.That(result.Financials.RecordedLaborCost, Is.EqualTo(100000m));
        });
    }

    [Test]
    public async Task GetResults_InconsistentExpenseAttribution_ShouldReturnNullCostAndMargin()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (seasonA, _) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var today = PlantSpatialSeeder.VietnamToday();

        var zoneB = await OperationalCostSummaryTestData.SeedExtraZoneAsync(_factory, o.OrchardId, "Zone B");
        var (seasonB, stageB) = await OperationalCostSummaryTestData.SeedSubsequentSeasonAsync(_factory, o, zoneId: zoneB);

        var taskT = await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed, today.AddDays(-5),
            seasonId: seasonB, stageId: stageB, zoneId: zoneB);

        var expenseE = await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, today.AddDays(-4), 70000m, seasonId: seasonA);

        await OperationalCostSummaryTestData.ForceExpenseLinksAsync(
            _factory, expenseE, taskId: taskT, zoneId: null, seasonId: seasonA);

        var result = await CropSeasonResultsTestData.GetResultsAsync(client, seasonA);

        Assert.Multiple(() =>
        {
            Assert.That(result.Financials.HasInconsistentCostAttribution, Is.True);
            Assert.That(result.Financials.DirectExpenses, Is.EqualTo(0m));
            Assert.That(result.Financials.EstimatedOperationalCost, Is.Null);
            Assert.That(result.Financials.EstimatedMargin, Is.Null);
        });
    }

    [Test]
    public async Task GetResults_ToolPurchaseWithoutAmount_ShouldReturnNullToolAmount()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (seasonId, _) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var today = PlantSpatialSeeder.VietnamToday();

        await OperationalCostSummaryTestData.SeedToolPurchaseAsync(
            _factory, o, CropSeasonResultsTestData.VietnamMorning(today.AddDays(-5)), 1m, unknownAmount: true);

        var result = await CropSeasonResultsTestData.GetResultsAsync(client, seasonId);

        Assert.Multiple(() =>
        {
            Assert.That(result.ToolPurchaseSpending.PurchaseCount, Is.EqualTo(1));
            Assert.That(result.ToolPurchaseSpending.Amount, Is.Null);
            Assert.That(result.ToolPurchaseSpending.HasUnknownAmount, Is.True);
            Assert.That(result.Financials.EstimatedOperationalCost, Is.EqualTo(0m));
        });
    }
}
