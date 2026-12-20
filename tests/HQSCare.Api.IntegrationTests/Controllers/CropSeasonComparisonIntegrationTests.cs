using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Application.Features.CropSeasons.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class CropSeasonComparisonIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new CustomWebApplicationFactory();
    }

    [SetUp]
    public void SetUp()
    {
        _client = _factory.CreateClient();
    }

    [TearDown]
    public void TearDown()
    {
        _client.Dispose();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _factory.Dispose();
    }

    [Test]
    public async Task CompareCropSeasons_Anonymous_ShouldReturn401Unauthorized()
    {
        var response = await _client.GetAsync($"/api/zones/{Guid.NewGuid()}/crop-seasons/compare?seasonIds={Guid.NewGuid()}&seasonIds={Guid.NewGuid()}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task CompareCropSeasons_CooperativeRepresentative_ShouldReturn403Forbidden()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync($"/api/zones/{Guid.NewGuid()}/crop-seasons/compare?seasonIds={Guid.NewGuid()}&seasonIds={Guid.NewGuid()}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task CompareCropSeasons_ForeignZone_ShouldReturn404NotFound()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var foreignZoneId = Guid.NewGuid();
        var response = await _client.GetAsync($"/api/zones/{foreignZoneId}/crop-seasons/compare?seasonIds={Guid.NewGuid()}&seasonIds={Guid.NewGuid()}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
        Assert.That(problem, Is.Not.Null);
        Assert.That(problem!.Extensions["errorCode"]?.ToString(), Is.EqualTo(ZoneErrors.NotFoundCode));
    }

    [Test]
    public async Task CompareCropSeasons_LessThanTwoSeasons_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid zoneId;
        Guid seasonId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (_, zone, _, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "CMP_ONE");
            zoneId = zone.Id;
            seasonId = season.Id;
        }

        var response = await _client.GetAsync($"/api/zones/{zoneId}/crop-seasons/compare?seasonIds={seasonId}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task CompareCropSeasons_DuplicateSeasons_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid zoneId;
        Guid seasonId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (_, zone, _, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "CMP_DUP");
            zoneId = zone.Id;
            seasonId = season.Id;
        }

        var response = await _client.GetAsync($"/api/zones/{zoneId}/crop-seasons/compare?seasonIds={seasonId}&seasonIds={seasonId}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task CompareCropSeasons_SeasonBelongingToDifferentZone_ShouldReturn404NotFound()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid zone1Id;
        Guid season1Id;
        Guid season2Id;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone1, variety, s1, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "CMP_Z1");
            zone1Id = zone1.Id;
            season1Id = s1.Id;

            // Seed second zone in the SAME orchard to respect IX_MemberOrchards_OwnerId
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var zone2 = Zone.Create(orchard.Id, $"Khu 2 {suffix}", MonitoringReportingTestHelpers.CreatePolygon(106.3, 10.3, 106.4, 10.4));
            db.Zones.Add(zone2);
#if !NAME_KEY_DROP
            db.Entry(zone2).Property<string>("ZoneCode").CurrentValue = ($"ZN_{suffix}"[..10]).Trim().ToUpperInvariant();
#endif

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var s2 = CropSeason.Create(
                zone2.Id,
                variety.Id,
                s1.CurrentLifecycleStage!.Id,
                s1.BaselineLifecycle!.Id,
                s1.InitialSeasonalStage!.Id,
                $"Mùa vụ Zone 2 {suffix}",
                today.AddDays(-30),
                baselineLifecycle: s1.BaselineLifecycle,
                zone: zone2).Value;

            db.CropSeasons.Add(s2);
            await db.SaveChangesAsync();
            season2Id = s2.Id;
        }

        var response = await _client.GetAsync($"/api/zones/{zone1Id}/crop-seasons/compare?seasonIds={season1Id}&seasonIds={season2Id}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
        Assert.That(problem, Is.Not.Null);
        Assert.That(problem!.Extensions["errorCode"]?.ToString(), Is.EqualTo(CropSeasonErrors.NotFoundCode));
    }

    [Test]
    public async Task CompareCropSeasons_ValidTwoSeasonsInSameZone_ShouldReturn200WithComparisonDto()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid zoneId;
        Guid season1Id;
        Guid season2Id;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, variety, s1, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "CMP_OK");
            var grade = HarvestGrade.Create(orchard.Id, variety.Id, "ABC Reject premium", 1).Value;
            db.HarvestGrades.Add(grade);
            await db.SaveChangesAsync();
            var harvest = HarvestRecord.Create(s1.Id, zone.Id, unit.Id, "KG",
                DateOnly.FromDateTime(DateTime.UtcNow), 125m, s1, 0m, [(grade, 125m)]).Value;
            db.HarvestRecords.Add(harvest);
            await db.SaveChangesAsync();
            zoneId = zone.Id;
            season1Id = s1.Id;

            // Seed second variety in the same orchard to respect UQ_ActiveCropSeason_Zone_Variety
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var fruitType = FruitType.Create($"Fruit 2 {suffix}");
            var variety2 = Variety.Create(fruitType.Id, "Ri6");
            db.FruitTypes.Add(fruitType);
            db.Varieties.Add(variety2);
#if !NAME_KEY_DROP
            db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_{suffix}"[..10]);
            db.Entry(variety2).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR_{suffix}"[..10]);
#endif

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var lifecycle2 = VarietyLifecycle.Create(orchard.Id, variety2.Id, today, version: 1).Value;
            var lStage2 = lifecycle2.AddLifecycleStage(10, "Kinh doanh").Value;
            var sStage2 = lStage2.AddSeasonalStage(10, "Ra hoa").Value;

            db.VarietyLifecycles.Add(lifecycle2);
            await db.SaveChangesAsync();

            var s2 = CropSeason.Create(
                zone.Id,
                variety2.Id,
                lStage2.Id,
                lifecycle2.Id,
                sStage2.Id,
                "Mùa vụ so sánh 2",
                today.AddDays(-60),
                baselineLifecycle: lifecycle2,
                zone: zone).Value;

            db.CropSeasons.Add(s2);
            await db.SaveChangesAsync();
            season2Id = s2.Id;
        }

        var response = await _client.GetAsync($"/api/zones/{zoneId}/crop-seasons/compare?seasonIds={season1Id}&seasonIds={season2Id}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var comparison = await response.Content.ReadFromJsonAsync<CropSeasonComparisonResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(comparison, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(comparison!.ZoneId, Is.EqualTo(zoneId));
            Assert.That(comparison.Seasons, Has.Count.EqualTo(2));
            Assert.That(comparison.Seasons[0].YieldMetrics, Is.Not.Null);
            Assert.That(comparison.Seasons[0].FinancialMetrics, Is.Not.Null);
            var harvested = comparison.Seasons.Single(s => s.CropSeasonId == season1Id).YieldMetrics;
            Assert.That(harvested.TotalActualYieldKg, Is.EqualTo(125m));
            Assert.That(harvested.GradeDistributions, Has.Count.EqualTo(1));
            Assert.That(harvested.GradeDistributions[0].GradeName, Is.EqualTo("ABC Reject premium"));
            Assert.That(harvested.GradeDistributions[0].TotalKg, Is.EqualTo(125m));
            Assert.That(harvested.GradeDistributions[0].Percentage, Is.EqualTo(100m));
        });
        using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        foreach (var season in json.RootElement.GetProperty("seasons").EnumerateArray())
        {
            var metrics = season.GetProperty("yieldMetrics");
            Assert.Multiple(() =>
            {
                Assert.That(metrics.TryGetProperty("totalGradeAKg", out _), Is.False);
                Assert.That(metrics.TryGetProperty("totalGradeBKg", out _), Is.False);
                Assert.That(metrics.TryGetProperty("totalGradeCKg", out _), Is.False);
                Assert.That(metrics.TryGetProperty("totalRejectedKg", out _), Is.False);
            });
        }
    }

    [Test]
    public async Task CompareCropSeasons_ContradictoryExpenseAttribution_ShouldMarkUnknownCostAndNullOperationalCost()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid zoneId;
        Guid season1Id;
        Guid season2Id;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, _, s1, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "CMP_CONTR");
            zoneId = zone.Id;
            season1Id = s1.Id;

            var suffix = Guid.NewGuid().ToString("N")[..8];
            var fruitType = FruitType.Create($"Fruit {suffix}");
            var variety2 = Variety.Create(fruitType.Id, "Ri6");
            db.FruitTypes.Add(fruitType);
            db.Varieties.Add(variety2);
#if !NAME_KEY_DROP
            db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_{suffix}"[..10]);
            db.Entry(variety2).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR_{suffix}"[..10]);
#endif

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var lifecycle2 = VarietyLifecycle.Create(orchard.Id, variety2.Id, today, version: 1).Value;
            var lStage2 = lifecycle2.AddLifecycleStage(10, "Kinh doanh").Value;
            var sStage2 = lStage2.AddSeasonalStage(10, "Ra hoa").Value;

            db.VarietyLifecycles.Add(lifecycle2);
            await db.SaveChangesAsync();

            var s2 = CropSeason.Create(
                zone.Id,
                variety2.Id,
                lStage2.Id,
                lifecycle2.Id,
                sStage2.Id,
                "Mùa vụ so sánh 2",
                today.AddDays(-60),
                baselineLifecycle: lifecycle2,
                zone: zone).Value;

            db.CropSeasons.Add(s2);
            await db.SaveChangesAsync();
            season2Id = s2.Id;

            // Care task linked to season 1
            var s1Stage = s1.Stages.First();
            var task = CareTask.CreateRoutine(
                orchard.Id,
                season1Id,
                s1Stage.Id,
                CareTaskTargetScope.Zone,
                today,
                cropSeason: s1,
                cropSeasonStage: s1Stage,
                targetZoneId: zoneId,
                targetZone: zone).Value;
            db.CareTasks.Add(task);
            await db.SaveChangesAsync();

            // Operational expense with contradictory attribution (explicit season 2 vs task in season 1)
            var expense = OperationalExpense.Create(
                orchard.Id,
                today,
                amount: 350_000m,
                ExpenseCategory.Other,
                relatedCropSeasonId: season2Id,
                relatedCareTaskId: task.Id,
                relatedCropSeason: s2,
                relatedCareTask: task).Value;
            db.OperationalExpenses.Add(expense);
            await db.SaveChangesAsync();
        }

        var response = await _client.GetAsync($"/api/zones/{zoneId}/crop-seasons/compare?seasonIds={season1Id}&seasonIds={season2Id}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var comparison = await response.Content.ReadFromJsonAsync<CropSeasonComparisonResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(comparison, Is.Not.Null);

        var s1Metrics = comparison!.Seasons.First(s => s.CropSeasonId == season1Id).FinancialMetrics;
        var s2Metrics = comparison.Seasons.First(s => s.CropSeasonId == season2Id).FinancialMetrics;

        Assert.Multiple(() =>
        {
            Assert.That(s1Metrics.HasUnknownCost, Is.False, "Missing material cost basis should be false when only attribution contradiction occurs.");
            Assert.That(s1Metrics.HasInconsistentAttribution, Is.True);
            Assert.That(s1Metrics.CostAttributionStatus, Is.EqualTo("InconsistentAttribution"));
            Assert.That(s1Metrics.EstimatedOperationalCost, Is.Null);
            Assert.That(s1Metrics.EstimatedMargin, Is.Null);

            Assert.That(s2Metrics.HasUnknownCost, Is.False, "Missing material cost basis should be false when only attribution contradiction occurs.");
            Assert.That(s2Metrics.HasInconsistentAttribution, Is.True);
            Assert.That(s2Metrics.CostAttributionStatus, Is.EqualTo("InconsistentAttribution"));
            Assert.That(s2Metrics.EstimatedOperationalCost, Is.Null);
            Assert.That(s2Metrics.EstimatedMargin, Is.Null);
        });
    }
}
