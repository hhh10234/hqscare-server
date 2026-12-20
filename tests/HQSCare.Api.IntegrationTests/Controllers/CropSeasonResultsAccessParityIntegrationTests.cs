using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class CropSeasonResultsAccessParityIntegrationTests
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

    private static async Task<JsonDocument> AssertProblemAsync(
        HttpResponseMessage response, HttpStatusCode status, string errorCode)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        var rawJson = await response.Content.ReadAsStringAsync();
        var doc = JsonDocument.Parse(rawJson);
        var root = doc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo((int)status));
            Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("https://datatracker.ietf.org/doc/html/rfc9457"));
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo(errorCode));
            Assert.That(root.GetProperty("traceId").GetString(), Does.Match("^[0-9a-f]{32}$"));
        });
        return doc;
    }

    private static void AssertValidationCode(JsonDocument doc, string field, string code)
    {
        var root = doc.RootElement;
        Assert.That(root.TryGetProperty("validationErrors", out var validationErrorsProp), Is.True, "ProblemDetails must contain validationErrors.");
        var validationErrors = validationErrorsProp.EnumerateArray().ToList();
        var matchingError = validationErrors.FirstOrDefault(e =>
            string.Equals(e.GetProperty("field").GetString(), field, StringComparison.OrdinalIgnoreCase));

        Assert.That(matchingError.ValueKind, Is.Not.EqualTo(JsonValueKind.Undefined),
            $"Must have validation error for field '{field}'.");
        Assert.That(matchingError.GetProperty("code").GetString(), Is.EqualTo(code));
    }

    [Test]
    public async Task GetResults_Anonymous_ShouldReturn401()
    {
        using var response = await _client.GetAsync(CropSeasonResultsTestData.ResultsUrl(Guid.NewGuid()));
        using var doc = await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
    }

    [Test]
    public async Task GetResults_CooperativeRepresentative_ShouldReturn403()
    {
        var (_, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (seasonId, _) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);

        var (repClient, _) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.CooperativeRepresentative);

        using var response = await repClient.GetAsync(CropSeasonResultsTestData.ResultsUrl(seasonId));
        using var doc = await AssertProblemAsync(response, HttpStatusCode.Forbidden, "Auth.Forbidden");
    }

    [Test]
    public async Task GetResults_SeasonOfAnotherOwner_ShouldReturn404CropSeasonNotFound()
    {
        var (_, ownerA) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerA);
        var (seasonId, _) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);

        var (clientB, _) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);

        using var response = await clientB.GetAsync(CropSeasonResultsTestData.ResultsUrl(seasonId));
        using var doc = await AssertProblemAsync(response, HttpStatusCode.NotFound, "CropSeason.NotFound");
    }

    [Test]
    public async Task GetResults_UnknownSeason_ShouldReturn404CropSeasonNotFound()
    {
        var (client, _) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);

        using var response = await client.GetAsync(CropSeasonResultsTestData.ResultsUrl(Guid.NewGuid()));
        using var doc = await AssertProblemAsync(response, HttpStatusCode.NotFound, "CropSeason.NotFound");
    }

    [Test]
    public async Task GetResults_EmptySeasonId_ShouldReturn400CropSeasonIdRequired()
    {
        var (client, _) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);

        using var response = await client.GetAsync(CropSeasonResultsTestData.ResultsUrl(Guid.Empty));
        using var doc = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        AssertValidationCode(doc, "cropSeasonId", "CropSeason.Id.Required");
    }

    [Test]
    public async Task GetResults_ShouldMatchCompareCropSeasons_ForSameSeason()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (season1, _) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o, closed: true);
        var (season2, stage2) = await OperationalCostSummaryTestData.SeedSubsequentSeasonAsync(_factory, o);
        var today = PlantSpatialSeeder.VietnamToday();

        var gradeA = await HarvestGradeTestData.SeedGradeAsync(_factory, o.OrchardId, o.VarietyId, "Grade A", 1);
        var gradeB = await HarvestGradeTestData.SeedGradeAsync(_factory, o.OrchardId, o.VarietyId, "Grade B", 2);

        await CropSeasonResultsTestData.SeedHarvestAsync(
            _factory, season2, "KG", 120m, today.AddDays(-9), discardedKg: 5m, [(gradeA, 60m), (gradeB, 25m)]);
        await CropSeasonResultsTestData.SeedHarvestAsync(
            _factory, season2, "TAN", 0.2m, today.AddDays(-7), discardedKg: null, [(gradeA, 150m)]);

        await CropSeasonResultsTestData.SeedRevenueAsync(_factory, season2, 800000m, today.AddDays(-6));
        await CropSeasonResultsTestData.SeedRevenueAsync(_factory, season2, 123456.78m, today.AddDays(-5));

        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Verified, today.AddDays(-4),
            seasonId: season2, stageId: stage2, laborCost: 150000m,
            materials: [new MaterialUse(3m, 2.25m, 987.6543m)]);

        await OperationalCostSummaryTestData.SeedTaskAsync(
            _factory, o, ownerId, CareTaskTargetScope.Zone, CareTaskStatus.Completed, today.AddDays(-4),
            seasonId: season2, stageId: stage2, laborCost: null);

        await OperationalCostSummaryTestData.SeedExpenseAsync(
            _factory, o.OrchardId, today.AddDays(-3), 45000.50m, seasonId: season2);

        var results = await CropSeasonResultsTestData.GetResultsAsync(client, season2);

        using var compareResponse = await client.GetAsync($"/api/zones/{o.ZoneId}/crop-seasons/compare?seasonIds={season1}&seasonIds={season2}");
        Assert.That(compareResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var comparison = await compareResponse.Content.ReadFromJsonAsync<CropSeasonComparisonResponse>(CropSeasonResultsTestData.JsonOptions);
        Assert.That(comparison, Is.Not.Null);
        var uc085 = comparison!.Seasons.Single(s => s.CropSeasonId == season2);

        Assert.Multiple(() =>
        {
            Assert.That(results.Yield.TotalYieldKg, Is.EqualTo(uc085.YieldMetrics.TotalActualYieldKg));

            Assert.That(results.Yield.Grades, Has.Count.EqualTo(uc085.YieldMetrics.GradeDistributions.Count));
            foreach (var g in uc085.YieldMetrics.GradeDistributions)
            {
                var match = results.Yield.Grades.Single(r => r.HarvestGradeId == g.GradeId);
                Assert.That(match.QuantityKg, Is.EqualTo(g.TotalKg));
                Assert.That(match.PercentageOfTotalYield, Is.EqualTo(g.Percentage));
            }

            var f = uc085.FinancialMetrics;
            Assert.That(results.Financials.RecordedRevenue, Is.EqualTo(f.TotalRecordedRevenue));
            Assert.That(results.Financials.VerifiedConsumableCost, Is.EqualTo(Math.Round(f.TotalVerifiedConsumableCost, 2, MidpointRounding.ToEven)));
            Assert.That(results.Financials.RecordedLaborCost, Is.EqualTo(f.TotalRecordedLaborCost));
            Assert.That(results.Financials.UnrecordedLaborTaskCount, Is.EqualTo(f.UnrecordedLaborTasksCount));
            Assert.That(results.Financials.HasUnrecordedLaborCost, Is.EqualTo(f.HasUnrecordedLaborCost));
            Assert.That(results.Financials.DirectExpenses, Is.EqualTo(f.TotalDirectExpenses));
            Assert.That(results.Financials.HasUnknownConsumableCost, Is.EqualTo(f.HasUnknownCost));
            Assert.That(results.Financials.HasInconsistentCostAttribution, Is.EqualTo(f.HasInconsistentAttribution));

            Assert.That(f.EstimatedOperationalCost, Is.Not.Null);
            var expectedCost = Math.Round(f.TotalVerifiedConsumableCost, 2, MidpointRounding.ToEven) + f.TotalRecordedLaborCost + f.TotalDirectExpenses;
            Assert.That(results.Financials.EstimatedOperationalCost, Is.EqualTo(expectedCost));
            Assert.That(results.Financials.EstimatedMargin, Is.EqualTo(f.TotalRecordedRevenue - expectedCost));
            Assert.That(Math.Abs(f.EstimatedOperationalCost!.Value - expectedCost), Is.LessThan(0.005m));

            Assert.That(results.Financials.VerifiedConsumableCost, Is.EqualTo(2222.22m));
            Assert.That(f.TotalVerifiedConsumableCost, Is.Not.EqualTo(results.Financials.VerifiedConsumableCost));
        });
    }

    [Test]
    public async Task GetResults_ShouldNotWriteData()
    {
        var (client, ownerId) = await TaskLaborCostTestData.CreateSignedInClientAsync(_factory, _client, _disposables, Roles.OrchardOwner);
        var o = await OperationalCostSummaryTestData.SeedOrchardAsync(_factory, ownerId);
        var (seasonId, _) = await OperationalCostSummaryTestData.SeedSeasonAsync(_factory, o);
        var today = PlantSpatialSeeder.VietnamToday();

        await CropSeasonResultsTestData.SeedHarvestAsync(
            _factory, seasonId, "KG", 50m, today.AddDays(-5), discardedKg: null, []);
        await CropSeasonResultsTestData.SeedRevenueAsync(_factory, seasonId, 100000m, today.AddDays(-4));

        byte[] initialRowVersion;
        int initialHistoryCount;
        int initialHarvestCount;
        int initialRevenueCount;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            initialRowVersion = await db.CropSeasons.AsNoTracking()
                .Where(s => s.Id == seasonId)
                .Select(s => s.RowVersion)
                .SingleAsync();
            initialHistoryCount = await db.ChangeHistories.CountAsync(h => h.EntityId == seasonId);
            initialHarvestCount = await db.HarvestRecords.CountAsync(r => r.CropSeasonId == seasonId);
            initialRevenueCount = await db.RevenueTransactions.CountAsync(r => r.CropSeasonId == seasonId);
        }

        var result1 = await CropSeasonResultsTestData.GetResultsAsync(client, seasonId);
        var result2 = await CropSeasonResultsTestData.GetResultsAsync(client, seasonId);

        byte[] finalRowVersion;
        int finalHistoryCount;
        int finalHarvestCount;
        int finalRevenueCount;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            finalRowVersion = await db.CropSeasons.AsNoTracking()
                .Where(s => s.Id == seasonId)
                .Select(s => s.RowVersion)
                .SingleAsync();
            finalHistoryCount = await db.ChangeHistories.CountAsync(h => h.EntityId == seasonId);
            finalHarvestCount = await db.HarvestRecords.CountAsync(r => r.CropSeasonId == seasonId);
            finalRevenueCount = await db.RevenueTransactions.CountAsync(r => r.CropSeasonId == seasonId);
        }

        Assert.Multiple(() =>
        {
            Assert.That(result1, Is.Not.Null);
            Assert.That(result2, Is.Not.Null);
            Assert.That(finalRowVersion, Is.EqualTo(initialRowVersion));
            Assert.That(finalHistoryCount, Is.EqualTo(initialHistoryCount));
            Assert.That(finalHarvestCount, Is.EqualTo(initialHarvestCount));
            Assert.That(finalRevenueCount, Is.EqualTo(initialRevenueCount));
        });
    }
}
