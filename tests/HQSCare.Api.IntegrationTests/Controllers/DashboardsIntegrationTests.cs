using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Dashboards.Contracts;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class DashboardsIntegrationTests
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
    public async Task GetOrchardOperationalDashboard_Anonymous_ShouldReturn401Unauthorized()
    {
        var response = await _client.GetAsync("/api/dashboards/orchard-operational");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
        Assert.That(problem, Is.Not.Null);
        Assert.That(problem!.Status, Is.EqualTo(401));
    }

    [Test]
    public async Task GetOrchardOperationalDashboard_CooperativeRepresentative_ShouldReturn403Forbidden()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync("/api/dashboards/orchard-operational");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
        Assert.That(problem, Is.Not.Null);
        Assert.That(problem!.Status, Is.EqualTo(403));
    }

    [Test]
    public async Task GetOrchardOperationalDashboard_OwnerWithoutOrchard_ShouldReturn404NotFound()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync("/api/dashboards/orchard-operational");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
        Assert.That(problem, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(problem!.Status, Is.EqualTo(404));
            Assert.That(problem.Extensions["errorCode"]?.ToString(), Is.EqualTo(DashboardErrors.OrchardNotFoundCode));
        });
    }

    [Test]
    public async Task GetOrchardOperationalDashboard_OwnerWithOrchard_ShouldReturn200AndAccurateKpis()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "KPI");
        }

        var response = await _client.GetAsync("/api/dashboards/orchard-operational");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dashboard = await response.Content.ReadFromJsonAsync<OrchardOperationalDashboardResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(dashboard, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(dashboard!.OrchardName, Does.StartWith("Vườn KPI"));
            Assert.That(dashboard.FinancialKpis, Is.Not.Null);
            Assert.That(dashboard.FinancialKpis.HasUnknownCost, Is.False);
            Assert.That(dashboard.ActiveStages, Is.Not.Empty);
            Assert.That(dashboard.DueCare, Is.Not.Null);
            Assert.That(dashboard.UpcomingWork, Is.Not.Null);
        });
    }

    [Test]
    public async Task GetOrchardOperationalDashboard_WithUnknownToolPurchaseSpending_ShouldReportNullAndFlagTrue()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, _, _, _, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "TOOL_UNK");

            var toolItem = InventoryItem.CreateReusableTool(
                orchard.Id,
                "Kéo cắt cành",
                unit.Id).Value;
            db.InventoryItems.Add(toolItem);
            await db.SaveChangesAsync();

            // Seed a tool purchase movement with Amount = null (unknown purchase spending)
            var movement = InventoryMovement.CreateToolPurchase(
                toolItem.Id,
                DateTimeOffset.UtcNow,
                quantity: 2,
                unitPrice: null,
                amount: null);
            db.InventoryMovements.Add(movement);
            await db.SaveChangesAsync();
        }

        var response = await _client.GetAsync("/api/dashboards/orchard-operational");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dashboard = await response.Content.ReadFromJsonAsync<OrchardOperationalDashboardResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(dashboard, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(dashboard!.FinancialKpis.HasUnknownToolPurchaseSpending, Is.True);
            Assert.That(dashboard.FinancialKpis.OrchardToolPurchaseSpending, Is.Null);
        });
    }

    [Test]
    public async Task GetOrchardOperationalDashboard_WithContradictoryExpenseAttribution_ShouldMarkUnknownCost()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, variety, season1, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "EXP_CONTR");

            // Create a second season in the same zone with distinct variety to respect UQ_ActiveCropSeason_Zone_Variety
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var fruitType = FruitType.Create($"Fruit {suffix}");
            db.FruitTypes.Add(fruitType);
#if !NAME_KEY_DROP
            db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_{suffix}"[..10]);
#endif

            var variety2 = Variety.Create(fruitType.Id, "Ri6");
            db.Varieties.Add(variety2);
#if !NAME_KEY_DROP
            db.Entry(variety2).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"VR_{suffix}"[..10]);
#endif

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var lifecycle2 = VarietyLifecycle.Create(orchard.Id, variety2.Id, today, version: 1).Value;
            var lStage2 = lifecycle2.AddLifecycleStage(10, "Kinh doanh").Value;
            var sStage2 = lStage2.AddSeasonalStage(10, "Ra hoa").Value;

            db.VarietyLifecycles.Add(lifecycle2);
            await db.SaveChangesAsync();

            var season2 = CropSeason.Create(
                zone.Id,
                variety2.Id,
                lStage2.Id,
                lifecycle2.Id,
                sStage2.Id,
                "Mùa vụ 2",
                today.AddDays(-20),
                baselineLifecycle: lifecycle2,
                zone: zone).Value;
            db.CropSeasons.Add(season2);
            await db.SaveChangesAsync();

            // Create a care task linked to season 1
            var s1Stage = season1.Stages.First();
            var task = CareTask.CreateRoutine(
                orchard.Id,
                season1.Id,
                s1Stage.Id,
                CareTaskTargetScope.Zone,
                today,
                cropSeason: season1,
                cropSeasonStage: s1Stage,
                targetZoneId: zone.Id,
                targetZone: zone).Value;
            db.CareTasks.Add(task);
            await db.SaveChangesAsync();

            // Create an expense linked explicitly to season 2 but with related task in season 1 (contradictory link!)
            var expense = OperationalExpense.Create(
                orchard.Id,
                today,
                amount: 500_000m,
                ExpenseCategory.Other,
                relatedCropSeasonId: season2.Id,
                relatedCareTaskId: task.Id,
                relatedCropSeason: season2,
                relatedCareTask: task).Value;
            db.OperationalExpenses.Add(expense);
            await db.SaveChangesAsync();
        }

        var response = await _client.GetAsync("/api/dashboards/orchard-operational");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dashboard = await response.Content.ReadFromJsonAsync<OrchardOperationalDashboardResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(dashboard, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(dashboard!.FinancialKpis.HasUnknownCost, Is.False, "Unknown material cost must NOT be set when only attribution contradiction occurs.");
            Assert.That(dashboard.FinancialKpis.CostAttributionStatus, Is.EqualTo("InconsistentAttribution"));
            Assert.That(dashboard.FinancialKpis.EstimatedOperationalCost, Is.Null);
            Assert.That(dashboard.FinancialKpis.EstimatedMargin, Is.Null);
            Assert.That(dashboard.CurrentSeasons.TotalCount, Is.GreaterThanOrEqualTo(2));
        });
    }

    [Test]
    public async Task GetOrchardOperationalIndicator_InvalidIndicator_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "IND_ERR");
        }

        var response = await _client.GetAsync("/api/dashboards/orchard-operational/indicators/NonExistentIndicator");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
        Assert.That(problem, Is.Not.Null);
        Assert.That(problem!.Status, Is.EqualTo(400));
    }

    [TestCase(OrchardDashboardIndicators.TodayWork)]
    [TestCase(OrchardDashboardIndicators.ActiveSeasons)]
    [TestCase(OrchardDashboardIndicators.DueCare)]
    [TestCase(OrchardDashboardIndicators.UpcomingWork)]
    [TestCase(OrchardDashboardIndicators.UnresolvedFindings)]
    [TestCase(OrchardDashboardIndicators.InventoryShortages)]
    public async Task GetOrchardOperationalIndicator_ValidIndicator_ShouldReturn200PagedList(string indicator)
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, _, season, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, $"IND_{indicator[..3]}");
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var stage = season.Stages.First();

            var task = CareTask.CreateRoutine(
                orchard.Id,
                season.Id,
                stage.Id,
                CareTaskTargetScope.Zone,
                today.AddDays(2),
                cropSeason: season,
                cropSeasonStage: stage,
                targetZoneId: zone.Id,
                targetZone: zone).Value;
            db.CareTasks.Add(task);

            var finding = Finding.Create(
                orchard.Id,
                today,
                InspectionScope.Zone,
                "Phát hiện rệp sáp",
                notes: null,
                affectedZoneId: zone.Id,
                affectedZone: zone).Value;
            db.Findings.Add(finding);

            var item = InventoryItem.CreateConsumableMaterial(orchard.Id, "Phân bón NPK", unit.Id).Value;
            db.InventoryItems.Add(item);

            await db.SaveChangesAsync();
        }

        var response = await _client.GetAsync($"/api/dashboards/orchard-operational/indicators/{indicator}?pageNumber=1&pageSize=10");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var list = await response.Content.ReadFromJsonAsync<PaginatedList<OrchardIndicatorItemResponse>>(TestJsonOptions.CaseInsensitive);
        Assert.That(list, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(list!.Metadata.PageNumber, Is.EqualTo(1));
            Assert.That(list.Items, Is.Not.Null);
        });
    }

    [Test]
    public async Task GetCooperativeCoordinationDashboard_OrchardOwner_ShouldReturn403Forbidden()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync("/api/dashboards/cooperative-coordination");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task GetCooperativeCoordinationDashboard_CooperativeRepresentative_ShouldReturn200()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync("/api/dashboards/cooperative-coordination");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dashboard = await response.Content.ReadFromJsonAsync<CooperativeCoordinationDashboardResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(dashboard, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(dashboard!.InputDemandSummary, Is.Not.Null);
            Assert.That(dashboard.ActiveCampaigns, Is.Not.Null);
            Assert.That(dashboard.OutputContracts, Is.Not.Null);
            Assert.That(dashboard.OpenSupplementaryRequests, Is.Not.Null);
            Assert.That(dashboard.PublishedSummaries, Is.Not.Null);
            Assert.That(dashboard.UnpublishedOrchards, Is.Not.Null);
        });
    }

    [Test]
    public async Task GetCooperativeCoordinationDashboard_UnpublishedOrchards_ShouldNotLeakPrivateSeasons()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        Guid orchardId;
        string orchardName;
#if !NAME_KEY_DROP
        string legacyCode;
#endif
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            // Keep the orchard near the beginning of each bounded list.
            var (orchard, _, _, _, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "!000_PRIV");
            orchardId = orchard.Id;
            orchardName = orchard.OrchardName;
#if !NAME_KEY_DROP
            legacyCode = db.Entry(orchard).Property<string>("OrchardCode").CurrentValue!;
#endif
        }

        using var response = await _client.GetAsync("/api/dashboards/cooperative-coordination?boundedLimit=50");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var dashboard = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var unpublished = dashboard.RootElement.GetProperty("unpublishedOrchards").GetProperty("items").EnumerateArray()
            .Single(item => item.GetProperty("orchardId").GetGuid() == orchardId);

        using var drilldownResponse = await _client.GetAsync(
            $"/api/dashboards/cooperative-coordination/indicators/{CooperativeDashboardIndicators.UnpublishedOrchards}?pageNumber=1&pageSize=50");
        Assert.That(drilldownResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var drilldown = JsonDocument.Parse(await drilldownResponse.Content.ReadAsStringAsync());
        var item = drilldown.RootElement.GetProperty("items").EnumerateArray()
            .Single(candidate => candidate.GetProperty("id").GetGuid() == orchardId);

        Assert.Multiple(() =>
        {
            Assert.That(unpublished.GetProperty("orchardName").GetString(), Is.EqualTo(orchardName));
            Assert.That(unpublished.TryGetProperty("orchardCode", out _), Is.False);
            Assert.That(item.GetProperty("title").GetString(), Is.EqualTo(orchardName));
            Assert.That(item.GetProperty("subtitle").ValueKind, Is.EqualTo(JsonValueKind.Null));
#if !NAME_KEY_DROP
            Assert.That(item.GetRawText(), Does.Not.Contain(legacyCode));
#endif
        });
    }

    [Test]
    public async Task InputCoordinationReads_KeepOrchardIdentityAndIndependentBusinessCodes()
    {
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (cooperativeToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        var suffix = Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        var today = PlantSpatialSeeder.VietnamToday();
        var orchard = MemberOrchard.Create($"Input test orchard {suffix}", "Test address", ownerId: ownerId);
#if !NAME_KEY_DROP
        var legacyCode = $"LEGACY_{suffix}";
#endif
        var unit = Unit.Create($"U{suffix}", "Kilogram");
        var product = InputProduct.Create($"Test fertilizer {suffix}", "Fertilizer", "Bag");
        var campaign = InputCampaign.Create($"Input test campaign {suffix}", InputCampaignMode.DemandCollection,
            "Test supplier", today.AddDays(30)).Value;
        var campaignItem = campaign.AddItem(product.Id, unit.Id, 10m).Value;
        Assert.That(campaign.Publish(today).IsSuccess, Is.True);
        Assert.That(campaignItem.RecordPurchase(20m, 10m).IsSuccess, Is.True);
        var demand = InputDemand.Create(campaign.Id, campaignItem.Id, orchard.Id, 15m, today, campaign).Value;
        Assert.That(demand.Allocate(12m, campaignItem, []).IsSuccess, Is.True);
        var handover = InputHandover.Create(campaign.Id, orchard.Id, $"HO-{suffix}", today).Value;
        Assert.That(handover.AddLine(campaignItem.Id, 10m, 12m, 12m).IsSuccess, Is.True);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            db.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = legacyCode;
#endif
            db.Units.Add(unit);
            db.InputProducts.Add(product);
            db.InputCampaigns.Add(campaign);
            db.InputDemands.Add(demand);
            db.InputHandovers.Add(handover);
            await db.SaveChangesAsync();
        }

        var campaignPath = $"/api/input-campaigns/{campaign.Id}";
        var orchardFilter = $"targetOrchardId={orchard.Id}";
        foreach (var (route, token) in new[] { ("my-demands", ownerToken), ("demands", cooperativeToken), ("allocations", cooperativeToken) })
        {
            using var page = await ReadAsAsync($"{campaignPath}/{route}?{orchardFilter}", token);
            var item = page.RootElement.GetProperty("items").EnumerateArray().Single();
            AssertOrchard(item, demand.Id);
            Assert.That(item.GetProperty("allocatedQuantity").GetDecimal(), Is.EqualTo(12m));
        }

        using var handovers = await ReadAsAsync($"/api/input-handovers?campaignId={campaign.Id}&{orchardFilter}", ownerToken);
        using var handoverDetail = await ReadAsAsync($"/api/input-handovers/{handover.Id}", ownerToken);
        foreach (var item in new[] { handovers.RootElement.GetProperty("items").EnumerateArray().Single(), handoverDetail.RootElement })
        {
            AssertOrchard(item, handover.Id);
            Assert.That(item.GetProperty("handoverCode").GetString(), Is.EqualTo(handover.HandoverCode));
        }

        using var campaignItems = await ReadAsAsync($"{campaignPath}/items", ownerToken);
        var campaignItemResponse = campaignItems.RootElement.GetProperty("items").EnumerateArray().Single();
        Assert.That(campaignItemResponse.GetProperty("id").GetGuid(), Is.EqualTo(campaignItem.Id));
        Assert.That(campaignItemResponse.GetProperty("unitCode").GetString(), Is.EqualTo(unit.Code));

        async Task<JsonDocument> ReadAsAsync(string path, string token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var result = await _client.SendAsync(request);
            Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.OK), path);
            return JsonDocument.Parse(await result.Content.ReadAsStringAsync());
        }

        void AssertOrchard(JsonElement item, Guid id)
        {
            Assert.That(item.GetProperty("id").GetGuid(), Is.EqualTo(id));
            Assert.That(item.GetProperty("targetOrchardId").GetGuid(), Is.EqualTo(orchard.Id));
            Assert.That(item.GetProperty("orchardName").GetString(), Is.EqualTo(orchard.OrchardName));
            Assert.That(Convert.FromBase64String(item.GetProperty("version").GetString()!), Is.Not.Empty);
            Assert.That(item.TryGetProperty("orchardCode", out _), Is.False);
#if !NAME_KEY_DROP
            Assert.That(item.GetRawText(), Does.Not.Contain(legacyCode));
#endif
        }
    }

    [TestCase(CooperativeDashboardIndicators.ActiveCampaigns)]
    [TestCase(CooperativeDashboardIndicators.OutputContracts)]
    [TestCase(CooperativeDashboardIndicators.ContractFulfillment)]
    [TestCase(CooperativeDashboardIndicators.OpenSupplementaryRequests)]
    [TestCase(CooperativeDashboardIndicators.PublishedSummaries)]
    [TestCase(CooperativeDashboardIndicators.UnpublishedOrchards)]
    public async Task GetCooperativeCoordinationIndicator_ValidIndicator_ShouldReturn200PagedList(string indicator)
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var suffix = Guid.NewGuid().ToString("N")[..8];

            var campaign = InputCampaign.Create(
                $"Chiến dịch {suffix}",
                InputCampaignMode.DemandCollection,
                "HTX trực tiếp liên hệ nhà cung cấp",
                today.AddDays(14)).Value;
            db.InputCampaigns.Add(campaign);

            var contract = OutputContract.Create($"HD_{suffix}"[..10], $"Công ty Xuất khẩu {suffix}", today, today.AddMonths(3)).Value;
            db.OutputContracts.Add(contract);

            await db.SaveChangesAsync();
        }

        var response = await _client.GetAsync($"/api/dashboards/cooperative-coordination/indicators/{indicator}?pageNumber=1&pageSize=10");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var list = await response.Content.ReadFromJsonAsync<PaginatedList<CooperativeIndicatorItemResponse>>(TestJsonOptions.CaseInsensitive);
        Assert.That(list, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(list!.Metadata.PageNumber, Is.EqualTo(1));
            Assert.That(list.Items, Is.Not.Null);
        });
    }

    [Test]
    public async Task GetCooperativeDashboard_ContractDeadline_IsDistinctFromSigningDate()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var signingDate = new DateOnly(2090, 1, 1);
        var deadline = signingDate.AddDays(45);
        Guid contractId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var contract = OutputContract.Create($"D{suffix}", "Deadline buyer", signingDate, deadline).Value;
            db.OutputContracts.Add(contract);
            await db.SaveChangesAsync();
            contractId = contract.Id;
        }

        var response = await _client.GetAsync("/api/dashboards/cooperative-coordination?boundedLimit=20");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var dashboard = await response.Content.ReadFromJsonAsync<CooperativeCoordinationDashboardResponse>(TestJsonOptions.CaseInsensitive);
        var item = dashboard!.OutputContracts.Items.Single(x => x.Id == contractId);
        Assert.Multiple(() =>
        {
            Assert.That(item.ContractDate, Is.EqualTo(signingDate));
            Assert.That(item.DeliveryDeadline, Is.EqualTo(deadline));
            Assert.That(item.TotalAcceptedQuantity, Is.Zero);
        });
    }

    [Test]
    public async Task GetRecordDetail_InvalidRecordType_ShouldReturn400BadRequest()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync($"/api/dashboards/records/InvalidType/{Guid.NewGuid()}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task GetRecordDetail_ForeignOrNonExistentRecord_ShouldReturn404NotFound()
    {
        var (token, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await _client.GetAsync($"/api/dashboards/records/CareTask/{Guid.NewGuid()}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestJsonOptions.CaseInsensitive);
        Assert.That(problem, Is.Not.Null);
        Assert.That(problem!.Extensions["errorCode"]?.ToString(), Is.EqualTo(DashboardErrors.NotFoundCode));
    }

    [Test]
    public async Task GetRecordDetail_OwnedRecord_ShouldReturn200SafeDetail()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid seasonId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (_, _, _, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "REC_OK");
            seasonId = season.Id;
        }

        var response = await _client.GetAsync($"/api/dashboards/records/CropSeason/{seasonId}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await response.Content.ReadFromJsonAsync<SafeRecordDetailResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.RecordId, Is.EqualTo(seasonId));
            Assert.That(detail.RecordType, Is.EqualTo("CropSeason"));
            Assert.That(detail.Title, Does.StartWith("Mùa vụ REC_OK"));
        });
    }

    [Test]
    public async Task GetRecordDetail_InputCampaign_Draft_ShouldReturn404ForNonHtx()
    {
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);

        Guid campaignId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "CMP_DRAFT");

            var campaign = InputCampaign.Create(
                "Chiến dịch Phân bón Đợt 1",
                InputCampaignMode.DemandCollection,
                "HTX trực tiếp liên hệ nhà cung cấp",
                DateOnly.FromDateTime(DateTime.UtcNow.AddDays(14))).Value;
            db.InputCampaigns.Add(campaign);
            await db.SaveChangesAsync();
            campaignId = campaign.Id;
        }

        var response = await _client.GetAsync($"/api/dashboards/records/InputCampaign/{campaignId}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [TestCase(1)]
    [TestCase(101)]
    public async Task GetRecordDetail_CareTask_ShouldReturn200SafeDetail(int resourceCount)
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid taskId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, _, season, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "REC_TSK");
            var stage = season.Stages.First();
            var task = CareTask.CreateRoutine(
                orchard.Id,
                season.Id,
                stage.Id,
                CareTaskTargetScope.Zone,
                DateOnly.FromDateTime(DateTime.UtcNow),
                workInstructions: "Inspect irrigation before watering",
                cropSeason: season,
                cropSeasonStage: stage,
                targetZoneId: zone.Id,
                targetZone: zone).Value;
            db.CareTasks.Add(task);
            await db.SaveChangesAsync();
            taskId = task.Id;
            for (var index = 0; index < resourceCount; index++)
            {
                var material = InventoryItem.CreateConsumableMaterial(orchard.Id, $"Task material {index}", unit.Id).Value;
                db.InventoryItems.Add(material);
                var reservation = task.AddPlannedResource(material, 3.5m,
                    new DateTimeOffset(2026, 11, 25, 1, 0, 0, TimeSpan.Zero));
                Assert.That(reservation.IsSuccess, Is.True);
            }
            await db.SaveChangesAsync();
        }

        var response = await _client.GetAsync($"/api/dashboards/records/CareTask/{taskId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await response.Content.ReadFromJsonAsync<SafeRecordDetailResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.RecordId, Is.EqualTo(taskId));
        Assert.That(detail.CareTask, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail.CareTask!.WorkInstructions, Is.EqualTo("Inspect irrigation before watering"));
            Assert.That(detail.CareTask.TargetScope, Is.EqualTo("Zone"));
            Assert.That(detail.CareTask.TargetZoneId, Is.Not.Null);
            Assert.That(detail.CareTask.TargetPlantIds, Is.Empty);
            Assert.That(detail.CareTask.TargetPlantsCount, Is.Zero);
            Assert.That(detail.CareTask.Materials, Has.Count.EqualTo(Math.Min(resourceCount, 100)));
            Assert.That(detail.CareTask.MaterialsCount, Is.EqualTo(resourceCount));
            Assert.That(detail.CareTask.Materials[0].ItemName, Does.StartWith("Task material "));
            Assert.That(detail.CareTask.Materials[0].PlannedQuantity, Is.EqualTo(3.5m));
            Assert.That(detail.CareTask.Materials[0].ActualQuantityUsed, Is.Null);
            Assert.That(detail.CareTask.DetailCollectionLimit, Is.EqualTo(100));
        });

        Guid notificationId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var notification = Notification.Create(ownerId, "TaskDue", "Inspect task",
                new DateTimeOffset(2026, 11, 25, 1, 0, 0, TimeSpan.Zero), "CareTask", taskId);
            db.Notifications.Add(notification);
            await db.SaveChangesAsync();
            notificationId = notification.Id;
        }
        var opened = await _client.PostAsync($"/api/notifications/{notificationId}/open", null);
        Assert.That(opened.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var notificationResult = await opened.Content.ReadFromJsonAsync<HQSCare.Application.Features.Notifications.Contracts.OpenNotificationResultResponse>(TestJsonOptions.CaseInsensitive);
        Assert.Multiple(() =>
        {
            Assert.That(notificationResult!.IsRead, Is.True);
            Assert.That(notificationResult.TargetAvailability, Is.EqualTo("Available"));
            Assert.That(notificationResult.Target!.CareTask!.WorkInstructions, Is.EqualTo("Inspect irrigation before watering"));
            Assert.That(notificationResult.Target.CareTask.MaterialsCount, Is.EqualTo(resourceCount));
        });

        var (foreignToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", foreignToken);
        var foreignResponse = await _client.GetAsync($"/api/dashboards/records/CareTask/{taskId}");
        Assert.That(foreignResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));

        var (htxToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", htxToken);
        var htxResponse = await _client.GetAsync($"/api/dashboards/records/CareTask/{taskId}");
        Assert.That(htxResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task GetRecordDetail_Finding_ShouldReturn200SafeDetail()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid findingId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, _, _, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "REC_FND");
            var finding = Finding.Create(
                orchard.Id,
                DateOnly.FromDateTime(DateTime.UtcNow),
                InspectionScope.Zone,
                "Phát hiện nấm lá",
                notes: null,
                affectedZoneId: zone.Id,
                affectedZone: zone).Value;
            db.Findings.Add(finding);
            await db.SaveChangesAsync();
            findingId = finding.Id;
        }

        var response = await _client.GetAsync($"/api/dashboards/records/Finding/{findingId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await response.Content.ReadFromJsonAsync<SafeRecordDetailResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.Finding, Is.Not.Null);
    }

    [Test]
    public async Task GetRecordDetail_InventoryItem_ShouldReturn200SafeDetail()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid itemId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, _, _, _, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "REC_INV");
            var item = InventoryItem.CreateConsumableMaterial(orchard.Id, "Thuốc trừ sâu Sinh học", unit.Id).Value;
            db.InventoryItems.Add(item);
            await db.SaveChangesAsync();
            itemId = item.Id;
        }

        var response = await _client.GetAsync($"/api/dashboards/records/InventoryItem/{itemId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await response.Content.ReadFromJsonAsync<SafeRecordDetailResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.InventoryItem, Is.Not.Null);
    }

    [Test]
    public async Task GetRecordDetail_MaterialWithStockAndReservation_ReturnsOnHandMinusReservedAsAvailable()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid itemId;
        var itemName = $"Mat_{Guid.NewGuid():N}"[..20];
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, _, _, _, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "REC_MAT1");
            var item = InventoryItem.CreateConsumableMaterial(orchard.Id, itemName, unit.Id).Value;
            var r1 = item.RecordStockReceipt(10m, 50000m, new DateTimeOffset(2026, 11, 6, 1, 0, 0, TimeSpan.Zero));
            Assert.That(r1.IsSuccess, Is.True);
            var r2 = item.ReserveMaterial(3m);
            Assert.That(r2.IsSuccess, Is.True);
            db.InventoryItems.Add(item);
            await db.SaveChangesAsync();
            itemId = item.Id;
        }

        var response = await _client.GetAsync($"/api/dashboards/records/InventoryItem/{itemId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await response.Content.ReadFromJsonAsync<SafeRecordDetailResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.InventoryItem, Is.Not.Null);
            Assert.That(detail.InventoryItem!.OnHandQuantity, Is.EqualTo(10m));
            Assert.That(detail.InventoryItem.ReservedQuantity, Is.EqualTo(3m));
            Assert.That(detail.InventoryItem.AvailableQuantity, Is.EqualTo(7m));
        });
    }

    [Test]
    public async Task GetRecordDetail_MaterialReservedAboveOnHand_ReturnsNegativeAvailable()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid itemId;
        var itemName = $"Mat_{Guid.NewGuid():N}"[..20];
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, _, _, _, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "REC_MAT2");
            var item = InventoryItem.CreateConsumableMaterial(orchard.Id, itemName, unit.Id).Value;
            var r1 = item.RecordStockReceipt(2m, 50000m, new DateTimeOffset(2026, 11, 6, 1, 0, 0, TimeSpan.Zero));
            Assert.That(r1.IsSuccess, Is.True);
            var r2 = item.ReserveMaterial(5m);
            Assert.That(r2.IsSuccess, Is.True);
            db.InventoryItems.Add(item);
            await db.SaveChangesAsync();
            itemId = item.Id;
        }

        var response = await _client.GetAsync($"/api/dashboards/records/InventoryItem/{itemId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await response.Content.ReadFromJsonAsync<SafeRecordDetailResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.InventoryItem, Is.Not.Null);
            Assert.That(detail.InventoryItem!.OnHandQuantity, Is.EqualTo(2m));
            Assert.That(detail.InventoryItem.ReservedQuantity, Is.EqualTo(5m));
            Assert.That(detail.InventoryItem.AvailableQuantity, Is.EqualTo(-3m));
        });
    }

    [Test]
    public async Task GetRecordDetail_Tool_KeepsToolAvailablePool()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid itemId;
        var itemName = $"Mat_{Guid.NewGuid():N}"[..20];
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, _, _, _, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "REC_TOOL");
            var item = InventoryItem.CreateReusableTool(orchard.Id, itemName, unit.Id).Value;
            var r = item.RecordToolPurchase(4, 120000m, new DateTimeOffset(2026, 11, 6, 1, 0, 0, TimeSpan.Zero));
            Assert.That(r.IsSuccess, Is.True);
            db.InventoryItems.Add(item);
            await db.SaveChangesAsync();
            itemId = item.Id;
        }

        decimal dbAvailable;
        using (var verifyScope = _factory.Services.CreateScope())
        {
            var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var dbItem = await verifyDb.InventoryItems.AsNoTracking().FirstAsync(i => i.Id == itemId);
            dbAvailable = dbItem.AvailableQuantity;
        }

        var response = await _client.GetAsync($"/api/dashboards/records/InventoryItem/{itemId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await response.Content.ReadFromJsonAsync<SafeRecordDetailResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.InventoryItem, Is.Not.Null);
            Assert.That(detail.InventoryItem!.AvailableQuantity, Is.EqualTo(dbAvailable));
            Assert.That(detail.InventoryItem.AvailableQuantity, Is.EqualTo(4m));
        });
    }

    [Test]
    public async Task GetRecordDetail_ExpectedCare_ShouldReturn200SafeDetail()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid expectedCareId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (_, _, _, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "REC_EXP");
            var care = await db.ExpectedCares.FirstAsync(ec => ec.CropSeasonStage!.CropSeasonId == season.Id);
            expectedCareId = care.Id;
        }

        var response = await _client.GetAsync($"/api/dashboards/records/ExpectedCare/{expectedCareId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await response.Content.ReadFromJsonAsync<SafeRecordDetailResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.ExpectedCare, Is.Not.Null);
    }

    [Test]
    public async Task GetRecordDetail_InputCampaign_Open_ShouldReturn200ForOwnerAndHtx()
    {
        var (ownerToken, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);

        Guid campaignId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (_, _, _, _, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "REC_CAMP");

            var campaign = InputCampaign.Create(
                "Chiến dịch Mua sắm Tập trung",
                InputCampaignMode.DemandCollection,
                "HTX hỗ trợ phân phối",
                DateOnly.FromDateTime(DateTime.UtcNow.AddDays(20))).Value;

            var inputProduct = InputProduct.Create(
                "Phân bón Ure",
                "Phân bón",
                "Bao 50kg");
            db.InputProducts.Add(inputProduct);
            await db.SaveChangesAsync();

            campaign.AddItem(inputProduct.Id, unit.Id, 15000m);
            campaign.Publish(DateOnly.FromDateTime(DateTime.UtcNow));
            db.InputCampaigns.Add(campaign);
            await db.SaveChangesAsync();
            campaignId = campaign.Id;
        }

        var response = await _client.GetAsync($"/api/dashboards/records/InputCampaign/{campaignId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await response.Content.ReadFromJsonAsync<SafeRecordDetailResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.InputCampaign, Is.Not.Null);
    }

    [Test]
    public async Task GetRecordDetail_OutputContract_Htx_ShouldReturn200SafeDetail()
    {
        var (htxToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", htxToken);

        Guid contractId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var contract = OutputContract.Create($"HD_{suffix}"[..10], $"Thương lái {suffix}", today, today.AddMonths(6)).Value;
            db.OutputContracts.Add(contract);
            await db.SaveChangesAsync();
            contractId = contract.Id;
        }

        var response = await _client.GetAsync($"/api/dashboards/records/OutputContract/{contractId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await response.Content.ReadFromJsonAsync<SafeRecordDetailResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.OutputContract, Is.Not.Null);
    }

    [Test]
    public async Task GetRecordDetail_SeasonProductionSummary_Owner_ShouldReturn200SafeDetail()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid summaryId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, _, variety, season, _, _) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "REC_SUM");
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var grade = HarvestGrade.Create(orchard.Id, variety.Id, "Loại 1", 1).Value;
            db.HarvestGrades.Add(grade);
            await db.SaveChangesAsync();

            var summary = SeasonProductionSummary.Create(
                season.Id,
                totalYield: 5000m,
                publicationDate: today,
                publishedAt: DateTimeOffset.UtcNow,
                publishedByUserId: ownerId,
                summaryGrades: [(grade.Id, "Loại 1", 5000m)],
                hasHarvestRecords: true).Value;
            db.SeasonProductionSummaries.Add(summary);
            await db.SaveChangesAsync();
            summaryId = summary.Id;
        }

        var response = await _client.GetAsync($"/api/dashboards/records/SeasonProductionSummary/{summaryId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await response.Content.ReadFromJsonAsync<SafeRecordDetailResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.SeasonProductionSummary, Is.Not.Null);
    }

    [Test]
    public async Task GetRecordDetail_SupplementaryRequest_Htx_ShouldReturn200SafeDetail()
    {
        var (_, _, _, _, suppOwnerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (htxToken, _, _, _, _) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", htxToken);

        Guid suppId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, _, _, _, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, suppOwnerId, "REC_SUP");
            var suffix = Guid.NewGuid().ToString("N")[..8];
            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var contract = OutputContract.Create($"HD_{suffix}"[..10], $"Đối tác {suffix}", today, today.AddMonths(3)).Value;
            db.OutputContracts.Add(contract);

            var fruitType = FruitType.Create($"Fruit {suffix}");
            db.FruitTypes.Add(fruitType);
#if !NAME_KEY_DROP
            db.Entry(fruitType).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"FT_{suffix}"[..10]);
#endif

            var cItem = contract.AddItem(fruitType.Id, unit.Id, "Tiêu chuẩn loại 1", 1000m, 50000m, today.AddMonths(2)).Value;
            var supp = SupplementaryRequest.Create(
                cItem.Id,
                orchard.Id,
                additionalQuantity: 200m,
                requestDate: today,
                deliveryDeadline: today.AddMonths(1),
                acceptedQuantitySoFar: 0m,
                requiredQuantity: 1000m,
                responseInformation: "Arrange replacement delivery").Value;
            db.SupplementaryRequests.Add(supp);
            await db.SaveChangesAsync();
            suppId = supp.Id;
        }

        var response = await _client.GetAsync($"/api/dashboards/records/SupplementaryRequest/{suppId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var detail = await response.Content.ReadFromJsonAsync<SafeRecordDetailResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.SupplementaryRequest, Is.Not.Null);
    }

    [Test]
    public async Task GetOrchardIndicator_ActiveSeasons_ExceedingBoundedLimit_Page2_ShouldReturnEnrichedSeasonMetrics()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        using var foreignClient = _factory.CreateClient();
        var (_, _, _, _, foreignOwnerId) = await foreignClient.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        Guid orchardId;
        Guid firstSeasonId;
        Guid sixthSeasonId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, variety, season1, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "ACTIVE_PAGED");
            orchardId = orchard.Id;
            firstSeasonId = season1.Id;

            var today = DateOnly.FromDateTime(_factory.Services.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime);

            // Create 5 more active seasons for a total of 6
            var grade = HarvestGrade.Create(orchard.Id, variety.Id, "Loai 1", 1).Value;
            db.HarvestGrades.Add(grade);
            var lifecycle = await db.VarietyLifecycles.FirstAsync(l => l.Id == season1.BaselineLifecycleId);
            await db.SaveChangesAsync();

            CropSeason? s6 = null;
            Zone? z6 = null;
            for (int i = 2; i <= 6; i++)
            {
                var zi = Zone.Create(orchard.Id, $"Khu {i}", MonitoringReportingTestHelpers.CreatePolygon(106.1 + (i * 0.01), 10.1, 106.2 + (i * 0.01), 10.2));
                db.Zones.Add(zi);
#if !NAME_KEY_DROP
                db.Entry(zi).Property<string>("ZoneCode").CurrentValue = ($"Z{i}_{Guid.NewGuid():N}"[..10]).Trim().ToUpperInvariant();
#endif
                var s = CropSeason.Create(
                    zi.Id,
                    variety.Id,
                    season1.CurrentLifecycleStageId,
                    season1.BaselineLifecycleId,
                    season1.InitialSeasonalStageId,
                    $"Mùa {i}",
                    today.AddDays(i * 10),
                    baselineLifecycle: lifecycle,
                    zone: zi).Value;
                db.CropSeasons.Add(s);
                if (i == 6)
                {
                    var carePlan = s.ApplyCarePlan(lifecycle, s.StartDate);
                    Assert.That(carePlan.IsSuccess, Is.True);
                    s6 = s;
                    z6 = zi;
                }
            }
            await db.SaveChangesAsync();
            sixthSeasonId = s6!.Id;

            // Add yield and revenue to the 6th season
            var record6 = HarvestRecord.Create(
                s6.Id,
                z6!.Id,
                unit.Id,
                "KG",
                today.AddDays(65),
                750m,
                s6,
                0m,
                [(grade, 750m)]).Value;
            db.HarvestRecords.Add(record6);

            var rev6 = RevenueTransaction.Create(
                s6.Id,
                z6.Id,
                RevenueSource.CooperativeContract,
                55000000m,
                today.AddDays(70),
                s6).Value;
            db.RevenueTransactions.Add(rev6);

            var season6Stage = s6.Stages.Single();
            var season1Stage = season1.Stages.Single();
            var season6Task = CareTask.CreateRoutine(orchard.Id, s6.Id, season6Stage.Id, CareTaskTargetScope.Zone,
                today.AddDays(65), cropSeason: s6, cropSeasonStage: season6Stage, targetZoneId: z6.Id, targetZone: z6).Value;
            var season1Task = CareTask.CreateRoutine(orchard.Id, season1.Id, season1Stage.Id, CareTaskTargetScope.Zone,
                today, cropSeason: season1, cropSeasonStage: season1Stage, targetZoneId: zone.Id, targetZone: zone).Value;
            await db.CareTasks.AddRangeAsync(season6Task, season1Task);

            var foreignOrchard = MemberOrchard.Create($"Foreign orchard {Guid.NewGuid():N}", "Fixture address",
                approximateArea: 5000m, contactInformation: "0901234567", ownerId: foreignOwnerId);
            db.MemberOrchards.Add(foreignOrchard);
#if !NAME_KEY_DROP
            db.Entry(foreignOrchard).Property<string>("OrchardCode").CurrentValue = $"FO_{Guid.NewGuid():N}"[..10];
#endif
            var historicalExpense = OperationalExpense.Create(foreignOrchard.Id, today, 800m, ExpenseCategory.Other).Value;
            db.OperationalExpenses.Add(historicalExpense);
            // The legacy rows can hold this pair of independent foreign keys even though current writes validate ownership.
            db.Entry(historicalExpense).Property(expense => expense.RelatedCropSeasonId).CurrentValue = s6.Id;
            await db.OperationalExpenses.AddRangeAsync(
                OperationalExpense.Create(orchard.Id, today, 100m, ExpenseCategory.Other,
                    relatedCropSeasonId: s6.Id, relatedCropSeason: s6).Value,
                OperationalExpense.Create(orchard.Id, today, 200m, ExpenseCategory.Other,
                    relatedCareTaskId: season6Task.Id, relatedCareTask: season6Task).Value,
                OperationalExpense.Create(orchard.Id, today, 400m, ExpenseCategory.Other,
                    relatedCropSeasonId: s6.Id, relatedCareTaskId: season6Task.Id,
                    relatedCropSeason: s6, relatedCareTask: season6Task).Value,
                OperationalExpense.Create(orchard.Id, today, 900m, ExpenseCategory.Other,
                    relatedCropSeasonId: s6.Id, relatedCareTaskId: season1Task.Id,
                    relatedCropSeason: s6, relatedCareTask: season1Task).Value,
                OperationalExpense.Create(orchard.Id, today, 50m, ExpenseCategory.Other,
                    relatedCropSeasonId: season1.Id, relatedCropSeason: season1).Value,
                OperationalExpense.Create(orchard.Id, today, 4000m, ExpenseCategory.Other).Value);

            await db.SaveChangesAsync();
        }

        var expenseCapture = new DashboardExpenseSqlCapture();
        using var monitoredFactory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services => services.AddSingleton<IInterceptor>(expenseCapture)));
        using var monitoredClient = monitoredFactory.CreateClient();
        monitoredClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        // 1. Overview has boundedLimit = 5, total is 6, items count is 5
        using var overviewResponse = await monitoredClient.GetAsync("/api/dashboards/orchard-operational?boundedLimit=5");
        Assert.That(overviewResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var overview = await overviewResponse.Content.ReadFromJsonAsync<OrchardOperationalDashboardResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(overview, Is.Not.Null);
        Assert.That(overview!.CurrentSeasons.TotalCount, Is.EqualTo(6));
        Assert.That(overview.CurrentSeasons.Items.Count, Is.EqualTo(5));

        Assert.Multiple(() =>
        {
            Assert.That(overview.FinancialKpis.TotalDirectExpenses, Is.EqualTo(750m));
            Assert.That(overview.FinancialKpis.CostAttributionStatus, Is.EqualTo("InconsistentAttribution"));
            Assert.That(overview.FinancialKpis.EstimatedOperationalCost, Is.Null);
            Assert.That(overview.FinancialKpis.EstimatedMargin, Is.Null);
        });
        var overviewSql = expenseCapture.Commands.Single();
        Assert.That(overviewSql.Parameters.Any(value => value is Guid id && id == orchardId), Is.True);
        expenseCapture.Commands.Clear();

        using var firstResponse = await monitoredClient.GetAsync(
            "/api/dashboards/orchard-operational/indicators/ActiveSeasons?pageNumber=1&pageSize=5");
        Assert.That(firstResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var firstPage = (await firstResponse.Content.ReadFromJsonAsync<PaginatedList<OrchardIndicatorItemResponse>>(
            TestJsonOptions.CaseInsensitive))!;
        Assert.That(firstPage.Items.Select(item => item.Id), Does.Not.Contain(sixthSeasonId));
        var firstSeasonFinancials = firstPage.Items.Single(item => item.Id == firstSeasonId).SeasonMetrics!;
        Assert.Multiple(() =>
        {
            Assert.That(firstSeasonFinancials.TotalDirectExpenses, Is.EqualTo(50m));
            Assert.That(firstSeasonFinancials.CostAttributionStatus, Is.EqualTo("InconsistentAttribution"));
            Assert.That(firstSeasonFinancials.EstimatedOperationalCost, Is.Null);
        });
        Assert.That(expenseCapture.Commands, Has.Count.EqualTo(1));
        expenseCapture.Commands.Clear();

        // 2. Query page 2 of ActiveSeasons indicator
        using var pagedResponse = await monitoredClient.GetAsync("/api/dashboards/orchard-operational/indicators/ActiveSeasons?pageNumber=2&pageSize=5");
        Assert.That(pagedResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var pagedList = await pagedResponse.Content.ReadFromJsonAsync<PaginatedList<OrchardIndicatorItemResponse>>(TestJsonOptions.CaseInsensitive);
        Assert.That(pagedList, Is.Not.Null);
        Assert.That(pagedList!.Metadata.TotalCount, Is.EqualTo(6));
        Assert.That(pagedList.Items.Count, Is.EqualTo(1));

        var sixthItem = pagedList.Items[0];
        Assert.That(sixthItem.Id, Is.EqualTo(sixthSeasonId));
        Assert.That(sixthItem.SeasonMetrics, Is.Not.Null, "SeasonMetrics must be enriched for paged active seasons.");
        Assert.That(sixthItem.SeasonMetrics!.CropSeasonId, Is.EqualTo(sixthSeasonId));
        Assert.That(sixthItem.SeasonMetrics.TotalActualYieldKg, Is.EqualTo(750m));
        Assert.That(sixthItem.SeasonMetrics.TotalRecordedRevenue, Is.EqualTo(55000000m));
        var pagedExpenseSql = expenseCapture.Commands.Single();
        Assert.Multiple(() =>
        {
            Assert.That(sixthItem.SeasonMetrics.TotalDirectExpenses, Is.EqualTo(1500m));
            Assert.That(sixthItem.SeasonMetrics.CostAttributionStatus, Is.EqualTo("InconsistentAttribution"));
            Assert.That(sixthItem.SeasonMetrics.EstimatedOperationalCost, Is.Null);
            Assert.That(sixthItem.SeasonMetrics.EstimatedMargin, Is.Null);
            Assert.That(pagedExpenseSql.Sql, Does.Match(@"(?s)WHERE.*\[RelatedCropSeasonId\].*OR.*\[CropSeasonId\]"));
            Assert.That(pagedExpenseSql.ContainsId(sixthSeasonId), Is.True);
            Assert.That(pagedExpenseSql.ContainsId(firstSeasonId), Is.False);
            Assert.That(pagedExpenseSql.ContainsId(orchardId), Is.False);
        });
    }

    private sealed class DashboardExpenseSqlCapture : DbCommandInterceptor
    {
        public ConcurrentQueue<ExpenseQuery> Commands { get; } = new();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("FROM [OperationalExpenses]", StringComparison.Ordinal))
            {
                Commands.Enqueue(new ExpenseQuery(
                    command.CommandText,
                    command.Parameters.Cast<DbParameter>().Select(parameter => parameter.Value).ToArray()));
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public sealed record ExpenseQuery(string Sql, object?[] Parameters)
        {
            public bool ContainsId(Guid expected) => Parameters.Any(value => value switch
            {
                Guid id => id == expected,
                string serialized => serialized.Contains(expected.ToString("D"), StringComparison.OrdinalIgnoreCase),
                _ => false
            });
        }
    }

    [Test]
    public async Task GetCooperativeIndicator_ItemDemands_PagedRead_ShouldReturnItemMetricsWithLogisticsStreams()
    {
        var (htxToken, _, _, _, adminId) = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", htxToken);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        Guid item1Id;
        Guid item2Id;
        var seededItemIds = new List<Guid>();

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var orchard = MemberOrchard.Create(
                $"Vườn Nhu Cầu {suffix}",
                "Tiền Giang",
                approximateArea: 5000m,
                contactInformation: "0901234567",
                ownerId: adminId);
            db.MemberOrchards.Add(orchard);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"VO_DEM_{suffix}".Trim().ToUpperInvariant();
#endif

            var unit1 = Unit.Create($"U1_{suffix}"[..8], "Kilogram", "KG");
            var unit2 = Unit.Create($"U2_{suffix}"[..8], "Chai 500ml", "CHAI");
            await db.Units.AddRangeAsync(unit1, unit2);

            var prod1 = InputProduct.Create($"NPK 16-16-8 {suffix}", "Phân bón", "Bao 50kg");
            var prod2 = InputProduct.Create($"Thuốc trừ sâu BT {suffix}", "Thuốc BVTV", "Chai 500ml");
            var prod3 = InputProduct.Create($"Phân hữu cơ vi sinh {suffix}", "Phân bón", "Bao 25kg");
            var prod4 = InputProduct.Create($"Khoáng chất Bo-Kẽm {suffix}", "Khoáng chất", "Chai 1 lít");
            var prod5 = InputProduct.Create($"Chế phẩm Trichoderma {suffix}", "Chế phẩm sinh học", "Gói 1kg");
            var prod6 = InputProduct.Create($"Thuốc trị nhện đỏ {suffix}", "Thuốc BVTV", "Chai 250ml");
            await db.InputProducts.AddRangeAsync(prod1, prod2, prod3, prod4, prod5, prod6);
            await db.SaveChangesAsync();

            var campaign = InputCampaign.Create(
                $"Chiến dịch VTNN {suffix}",
                InputCampaignMode.DemandCollection,
                "Nhà cung cấp tổng hợp Miền Tây",
                today.AddDays(30)).Value;
            db.InputCampaigns.Add(campaign);
            await db.SaveChangesAsync();

            var ci1 = campaign.AddItem(prod1.Id, unit1.Id, estimatedUnitPrice: 50000m).Value;
            var ci2 = campaign.AddItem(prod2.Id, unit2.Id, estimatedUnitPrice: 80000m).Value;
            var ci3 = campaign.AddItem(prod3.Id, unit1.Id, estimatedUnitPrice: 30000m).Value;
            var ci4 = campaign.AddItem(prod4.Id, unit2.Id, estimatedUnitPrice: 60000m).Value;
            var ci5 = campaign.AddItem(prod5.Id, unit1.Id, estimatedUnitPrice: 40000m).Value;
            var ci6 = campaign.AddItem(prod6.Id, unit2.Id, estimatedUnitPrice: 75000m).Value;

            campaign.Publish(today);
            await db.SaveChangesAsync();

            item1Id = ci1.Id;
            item2Id = ci2.Id;
            seededItemIds.AddRange([ci1.Id, ci2.Id, ci3.Id, ci4.Id, ci5.Id, ci6.Id]);

            // Item 1 logistics stream (6 distinct values across 6 streams, unit1 = Kilogram)
            // Requested (100) -> Purchased (90) -> Allocated (85) -> SupplierReceived (80) -> HandedOver (75) -> ConfirmedReceived (70)
            ci1.RecordPurchase(purchasedQuantity: 90m, unitPrice: 50000m);
            var demand1 = InputDemand.Create(campaign.Id, ci1.Id, orchard.Id, requestedQuantity: 100m, today, campaign).Value;
            demand1.Allocate(85m, ci1, []);
            db.InputDemands.Add(demand1);

            var delivery1 = SupplierDelivery.Create(campaign.Id, $"DEL1-{suffix}", today).Value;
            delivery1.AddLine(ci1.Id, receivedQuantity: 80m, ci1, 0m);
            db.SupplierDeliveries.Add(delivery1);

            var handover1 = InputHandover.Create(campaign.Id, orchard.Id, $"HO1-{suffix}", today).Value;
            var hoLine1 = handover1.AddLine(ci1.Id, handoverQuantity: 75m, remainingAllocation: 85m, availableStock: 80m).Value;
            var conf1 = handover1.Confirm(adminId, DateTimeOffset.UtcNow, new Dictionary<Guid, (decimal, string?)> { [hoLine1.Id] = (70m, "Thất thoát 5kg khi vận chuyển") });
            Assert.That(conf1.IsSuccess, Is.True, "Handover 1 confirmation must succeed.");
            db.InputHandovers.Add(handover1);

            // Item 2 logistics stream (6 distinct values across 6 streams, unit2 = Chai 500ml)
            // Requested (50) -> Purchased (45) -> Allocated (40) -> SupplierReceived (35) -> HandedOver (30) -> ConfirmedReceived (25)
            ci2.RecordPurchase(purchasedQuantity: 45m, unitPrice: 80000m);
            var demand2 = InputDemand.Create(campaign.Id, ci2.Id, orchard.Id, requestedQuantity: 50m, today, campaign).Value;
            demand2.Allocate(40m, ci2, []);
            db.InputDemands.Add(demand2);

            var delivery2 = SupplierDelivery.Create(campaign.Id, $"DEL2-{suffix}", today).Value;
            delivery2.AddLine(ci2.Id, receivedQuantity: 35m, ci2, 0m);
            db.SupplierDeliveries.Add(delivery2);

            var handover2 = InputHandover.Create(campaign.Id, orchard.Id, $"HO2-{suffix}", today).Value;
            var hoLine2 = handover2.AddLine(ci2.Id, handoverQuantity: 30m, remainingAllocation: 40m, availableStock: 35m).Value;
            var conf2 = handover2.Confirm(adminId, DateTimeOffset.UtcNow, new Dictionary<Guid, (decimal, string?)> { [hoLine2.Id] = (25m, "Bể 5 chai khi bốc dỡ") });
            Assert.That(conf2.IsSuccess, Is.True, "Handover 2 confirmation must succeed.");
            db.InputHandovers.Add(handover2);

            // Items 3 to 6 minimal valid purchases/demands
            ci3.RecordPurchase(purchasedQuantity: 20m, unitPrice: 30000m);
            var demand3 = InputDemand.Create(campaign.Id, ci3.Id, orchard.Id, requestedQuantity: 20m, today, campaign).Value;
            db.InputDemands.Add(demand3);

            ci4.RecordPurchase(purchasedQuantity: 15m, unitPrice: 60000m);
            ci5.RecordPurchase(purchasedQuantity: 10m, unitPrice: 40000m);
            ci6.RecordPurchase(purchasedQuantity: 5m, unitPrice: 75000m);

            await db.SaveChangesAsync();
        }

        // 1. Verify overview bounding behavior: total items reflects all seeded campaign items, but overview list is bounded (<= 5)
        var overviewResponse = await _client.GetAsync("/api/dashboards/cooperative-coordination");
        Assert.That(overviewResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var overview = await overviewResponse.Content.ReadFromJsonAsync<CooperativeCoordinationDashboardResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(overview, Is.Not.Null);
        Assert.That(overview!.InputDemandSummary.TotalItemsCount, Is.GreaterThanOrEqualTo(6), "Total items across active campaigns must be at least 6.");
        Assert.That(overview.InputDemandSummary.ItemDemands.Count, Is.LessThanOrEqualTo(5), "Overview item demands section must be bounded to maximum 5 items.");

        // 2. Page 1 read: request page 1 with pageSize = 5
        var page1Response = await _client.GetAsync("/api/dashboards/cooperative-coordination/indicators/ItemDemands?pageNumber=1&pageSize=5");
        Assert.That(page1Response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var page1 = await page1Response.Content.ReadFromJsonAsync<PaginatedList<CooperativeIndicatorItemResponse>>(TestJsonOptions.CaseInsensitive);
        Assert.That(page1, Is.Not.Null);
        Assert.That(page1!.Metadata.TotalCount, Is.GreaterThanOrEqualTo(6), "Total count across pages must be at least 6.");
        Assert.That(page1.Items.Count, Is.EqualTo(5), "Page 1 must return exactly 5 items when bounded by pageSize = 5.");

        // 3. Other active campaigns can push seeded items beyond the second page.
        var allRetrieved = page1.Items.ToList();
        for (var pageNumber = 2; pageNumber <= page1.Metadata.TotalPages; pageNumber++)
        {
            using var response = await _client.GetAsync($"/api/dashboards/cooperative-coordination/indicators/ItemDemands?pageNumber={pageNumber}&pageSize=5");
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            var page = await response.Content.ReadFromJsonAsync<PaginatedList<CooperativeIndicatorItemResponse>>(TestJsonOptions.CaseInsensitive);
            Assert.That(page, Is.Not.Null);
            Assert.That(page!.Metadata.PageNumber, Is.EqualTo(pageNumber));
            Assert.That(page.Items.Count, Is.InRange(1, 5));
            allRetrieved.AddRange(page.Items);
        }

        Assert.That(allRetrieved.Count, Is.EqualTo(page1.Metadata.TotalCount));
        var retrievedIds = allRetrieved.Select(x => x.Id).ToList();
        Assert.That(retrievedIds, Is.Unique, "Items must not repeat across pages.");
        Assert.That(retrievedIds, Is.SupersetOf(seededItemIds), "All six seeded items must be retrievable.");

        // 4. Verify all 6 logistics streams and unit precision on seeded items
        var item1Dto = allRetrieved.FirstOrDefault(x => x.Id == item1Id);
        Assert.That(item1Dto, Is.Not.Null, "Seeded Item 1 must be retrievable across pages.");
        Assert.That(item1Dto!.Indicator, Is.EqualTo(CooperativeDashboardIndicators.ItemDemands));
        Assert.That(item1Dto.ItemMetrics, Is.Not.Null, "ItemMetrics must be populated on Item 1.");

        var m1 = item1Dto.ItemMetrics!;
        Assert.That(m1.ProductName, Does.StartWith("NPK 16-16-8"));
        Assert.That(m1.UnitName, Is.EqualTo("Kilogram"));
        Assert.That(m1.TotalRequestedQuantity, Is.EqualTo(100m), "Item 1 Requested must match 100m.");
        Assert.That(m1.TotalPurchasedQuantity, Is.EqualTo(90m), "Item 1 Purchased must match 90m.");
        Assert.That(m1.TotalAllocatedQuantity, Is.EqualTo(85m), "Item 1 Allocated must match 85m.");
        Assert.That(m1.TotalReceivedQuantity, Is.EqualTo(80m), "Item 1 SupplierReceived must match 80m.");
        Assert.That(m1.TotalHandedOverQuantity, Is.EqualTo(75m), "Item 1 HandedOver must match 75m.");
        Assert.That(m1.TotalConfirmedReceivedQuantity, Is.EqualTo(70m), "Item 1 ConfirmedReceived must match 70m.");

        var item2Dto = allRetrieved.FirstOrDefault(x => x.Id == item2Id);
        Assert.That(item2Dto, Is.Not.Null, "Seeded Item 2 must be retrievable across pages.");
        Assert.That(item2Dto!.Indicator, Is.EqualTo(CooperativeDashboardIndicators.ItemDemands));
        Assert.That(item2Dto.ItemMetrics, Is.Not.Null, "ItemMetrics must be populated on Item 2.");

        var m2 = item2Dto.ItemMetrics!;
        Assert.That(m2.ProductName, Does.StartWith("Thuốc trừ sâu BT"));
        Assert.That(m2.UnitName, Is.EqualTo("Chai 500ml"));
        Assert.That(m2.TotalRequestedQuantity, Is.EqualTo(50m), "Item 2 Requested must match 50m.");
        Assert.That(m2.TotalPurchasedQuantity, Is.EqualTo(45m), "Item 2 Purchased must match 45m.");
        Assert.That(m2.TotalAllocatedQuantity, Is.EqualTo(40m), "Item 2 Allocated must match 40m.");
        Assert.That(m2.TotalReceivedQuantity, Is.EqualTo(35m), "Item 2 SupplierReceived must match 35m.");
        Assert.That(m2.TotalHandedOverQuantity, Is.EqualTo(30m), "Item 2 HandedOver must match 30m.");
        Assert.That(m2.TotalConfirmedReceivedQuantity, Is.EqualTo(25m), "Item 2 ConfirmedReceived must match 25m.");

        // 5. Verify that items bounded in overview have full read path via indicators
        var overviewIds = overview.InputDemandSummary.ItemDemands.Select(x => x.CampaignItemId).ToHashSet();
        foreach (var boundedId in overviewIds)
        {
            var foundInPaged = allRetrieved.Any(x => x.Id == boundedId);
            Assert.That(foundInPaged, Is.True, $"Bounded overview item {boundedId} must have complete detail available via paged indicators.");
        }
    }

    [Test]
    public async Task GetRecordDetail_CropSeason_ShouldReturnEnrichedYieldAndFinancialMetrics()
    {
        var (token, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        Guid seasonId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var (orchard, zone, variety, season, _, unit) = await MonitoringReportingTestHelpers.SeedOrchardHierarchyAsync(db, ownerId, "DETAIL_METRICS");
            seasonId = season.Id;

            var today = DateOnly.FromDateTime(DateTime.UtcNow);
            var grade = HarvestGrade.Create(orchard.Id, variety.Id, "Loai 1", 1).Value;
            db.HarvestGrades.Add(grade);
            await db.SaveChangesAsync();

            var record = HarvestRecord.Create(
                season.Id,
                zone.Id,
                unit.Id,
                "KG",
                today,
                900m,
                season,
                0m,
                [(grade, 900m)]).Value;
            db.HarvestRecords.Add(record);

            var rev = RevenueTransaction.Create(
                season.Id,
                zone.Id,
                RevenueSource.CooperativeContract,
                80000000m,
                today,
                season).Value;
            db.RevenueTransactions.Add(rev);

            await db.SaveChangesAsync();
        }

        var response = await _client.GetAsync($"/api/dashboards/records/CropSeason/{seasonId}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var detail = await response.Content.ReadFromJsonAsync<SafeRecordDetailResponse>(TestJsonOptions.CaseInsensitive);
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.CropSeason, Is.Not.Null);
        Assert.That(detail.CropSeason!.TotalActualYieldKg, Is.EqualTo(900m));
        Assert.That(detail.CropSeason.TotalRecordedRevenue, Is.EqualTo(80000000m));
    }
}
