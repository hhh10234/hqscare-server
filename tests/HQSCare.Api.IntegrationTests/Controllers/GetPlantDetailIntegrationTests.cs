using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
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
public class GetPlantDetailIntegrationTests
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

    private async Task<HttpResponseMessage> GetAsync(string url, string? token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await _client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PostStatusChangeAsync(
        Guid plantId,
        string token,
        string? rowVersion = null)
    {
        var today = PlantSpatialSeeder.VietnamToday();
        var effectiveDate = today.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        string? resolvedRowVersion = rowVersion;
        if (resolvedRowVersion is null)
        {
            using var getResp = await GetAsync($"/api/plants/{plantId}", token);
            if (getResp.IsSuccessStatusCode)
            {
                using var getDoc = JsonDocument.Parse(await getResp.Content.ReadAsStringAsync());
                if (getDoc.RootElement.TryGetProperty("rowVersion", out var prop))
                {
                    resolvedRowVersion = prop.GetString();
                }
            }
        }

        var body = new
        {
            newStatus = "Dead",
            effectiveDate,
            reason = "Tree died after flooding.",
            rowVersion = resolvedRowVersion
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/plants/{plantId}/status-changes")
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return await _client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PostReplaceAsync(
        Guid positionId,
        string token,
        Guid? currentPlantId,
        Guid varietyId,
        string? rowVersion = null)
    {
        var today = PlantSpatialSeeder.VietnamToday();
        var plantingDate = today.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        string? resolvedRowVersion = rowVersion;
        if (resolvedRowVersion is null && currentPlantId.HasValue)
        {
            using var getResp = await GetAsync($"/api/plants/{currentPlantId.Value}", token);
            if (getResp.IsSuccessStatusCode)
            {
                using var getDoc = JsonDocument.Parse(await getResp.Content.ReadAsStringAsync());
                if (getDoc.RootElement.TryGetProperty("rowVersion", out var prop))
                {
                    resolvedRowVersion = prop.GetString();
                }
            }
        }

        var body = new Dictionary<string, object?>
        {
            ["currentPlantId"] = currentPlantId,
            ["varietyId"] = varietyId,
            ["plantingDate"] = plantingDate,
            ["reason"] = "Old tree removed after storm damage."
        };

        if (resolvedRowVersion is not null)
        {
            body["rowVersion"] = resolvedRowVersion;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/plants/positions/{positionId}/replacements")
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return await _client.SendAsync(request);
    }

    private static async Task<JsonDocument> AssertProblemAsync(
        HttpResponseMessage response,
        HttpStatusCode status,
        string errorCode)
    {
        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        var content = await response.Content.ReadAsStringAsync();
        var doc = JsonDocument.Parse(content);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo(errorCode));
            Assert.That(root.GetProperty("status").GetInt32(), Is.EqualTo((int)status));
            Assert.That(root.TryGetProperty("traceId", out var traceIdProp), Is.True);
            Assert.That(traceIdProp.GetString(), Has.Length.EqualTo(32));
        });

        return doc;
    }

    [TestCase("Active", false)]
    [TestCase("Dead", false)]
    [TestCase("Removed", false)]
    [TestCase("Ended", false)]
    [TestCase("Dead", true)]
    [TestCase("Removed", true)]
    [TestCase("Ended", true)]
    public async Task GetById_AfterRegistrationInSeparateRequest_PreservesBiologicalTimeline(string initialStatus, bool sameDay)
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPositionWithoutPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();
        var plantingDate = today.AddDays(-30);
        var effectiveDate = sameDay ? plantingDate : today.AddDays(-5);
        var terminal = initialStatus != "Active";
        using var registerRequest = new HttpRequestMessage(HttpMethod.Post, $"/api/orchards/{seeded.OrchardId}/plants/registrations")
        {
            Content = JsonContent.Create(new
            {
                mode = "SelectedPositions",
                positionIds = new[] { seeded.PositionId },
                varietyId = seeded.VarietyId,
                plantingDate,
                initialStatus,
                statusEffectiveDate = terminal ? (DateOnly?)effectiveDate : null,
                statusReason = terminal ? "  Historical registration.  " : null,
                notes = "  Nursery record.  "
            })
        };
        registerRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);
        using var registration = await _client.SendAsync(registerRequest);
        Assert.That(registration.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var registered = JsonDocument.Parse(await registration.Content.ReadAsStringAsync());
        var plantId = registered.RootElement.GetProperty("registeredPlantIds")[0].GetGuid();

        using var response = await GetAsync($"/api/plants/{plantId}", owner.Token);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var detail = document.RootElement;
        using var historyResponse = await GetAsync($"/api/plants/positions/{seeded.PositionId}/history", owner.Token);
        Assert.That(historyResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var history = JsonDocument.Parse(await historyResponse.Content.ReadAsStringAsync());
        Assert.Multiple(() =>
        {
            Assert.That(detail.GetProperty("id").GetGuid(), Is.EqualTo(plantId));
            Assert.That(detail.GetProperty("varietyId").GetGuid(), Is.EqualTo(seeded.VarietyId));
            Assert.That(detail.GetProperty("location").GetProperty("positionId").GetGuid(), Is.EqualTo(seeded.PositionId));
            Assert.That(detail.GetProperty("plantingDate").GetString(), Is.EqualTo(plantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            Assert.That(detail.GetProperty("lifecycleStatus").GetString(), Is.EqualTo(initialStatus));
            Assert.That(detail.GetProperty("isEnded").GetBoolean(), Is.EqualTo(terminal));
            Assert.That(detail.GetProperty("notes").GetString(), Is.EqualTo("Nursery record."));
            Assert.That(detail.GetProperty("replacesPlantId").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(Convert.FromBase64String(detail.GetProperty("rowVersion").GetString()!), Has.Length.EqualTo(8));
            var timeline = detail.GetProperty("statusHistory");
            Assert.That(timeline.GetArrayLength(), Is.EqualTo(terminal ? 2 : 1));
            Assert.That(timeline[0].GetProperty("status").GetString(), Is.EqualTo(initialStatus));
            if (terminal)
            {
                Assert.That(detail.GetProperty("statusEffectiveDate").GetString(), Is.EqualTo(effectiveDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                Assert.That(detail.GetProperty("statusReason").GetString(), Is.EqualTo("Historical registration."));
                Assert.That(timeline[0].GetProperty("effectiveDate").GetString(), Is.EqualTo(effectiveDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
                Assert.That(timeline[1].GetProperty("status").GetString(), Is.EqualTo("Active"));
            }

            Assert.That(timeline[terminal ? 1 : 0].GetProperty("effectiveDate").GetString(), Is.EqualTo(plantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            Assert.That(history.RootElement.GetProperty("plantCount").GetInt32(), Is.EqualTo(1));
            Assert.That(history.RootElement.GetProperty("plants")[0].GetProperty("plantId").GetGuid(), Is.EqualTo(plantId));
        });

        using var replacement = await PostReplaceAsync(seeded.PositionId, owner.Token, terminal ? null : plantId, seeded.VarietyId);
        Assert.That(replacement.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var replacementDocument = JsonDocument.Parse(await replacement.Content.ReadAsStringAsync());
        var replacementId = replacementDocument.RootElement.GetProperty("id").GetGuid();
        using var replacementDetail = await GetAsync(replacement.Headers.Location!.ToString(), owner.Token);
        Assert.That(replacementDetail.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var replacementRead = JsonDocument.Parse(await replacementDetail.Content.ReadAsStringAsync());
        Assert.Multiple(() =>
        {
            Assert.That(replacementRead.RootElement.GetProperty("id").GetGuid(), Is.EqualTo(replacementId));
            Assert.That(replacementRead.RootElement.GetProperty("replacesPlantId").GetGuid(), Is.EqualTo(plantId));
            Assert.That(replacementRead.RootElement.GetProperty("positionHistoryCount").GetInt32(), Is.EqualTo(2));
            Assert.That(replacementRead.RootElement.GetProperty("positionHistory")[0].GetProperty("plantId").GetGuid(), Is.EqualTo(replacementId));
            Assert.That(replacementRead.RootElement.GetProperty("positionHistory")[1].GetProperty("plantId").GetGuid(), Is.EqualTo(plantId));
        });
    }

    [Test]
    public async Task GetById_WhenOwnerViewsActivePlant_Returns200WithCurrentInfo()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var response = await GetAsync($"/api/plants/{seeded.PlantId}", owner.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("id").GetGuid(), Is.EqualTo(seeded.PlantId));

            var rowVersionBase64 = root.GetProperty("rowVersion").GetString();
            Assert.That(rowVersionBase64, Is.Not.Null.And.Not.Empty);
            var rowVersionBytes = Convert.FromBase64String(rowVersionBase64!);
            Assert.That(rowVersionBytes, Has.Length.EqualTo(8));

            var location = root.GetProperty("location");
            AssertSeededLocation(location, seeded);
            Assert.That(location.GetProperty("location").GetProperty("type").GetString(), Is.EqualTo("Point"));

            Assert.That(root.GetProperty("varietyId").GetGuid(), Is.EqualTo(seeded.VarietyId));
            Assert.That(root.GetProperty("varietyName").GetString(), Is.EqualTo("Cam Sanh"));
            Assert.That(root.TryGetProperty("varietyCode", out _), Is.False);
            Assert.That(root.GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Active"));
            Assert.That(root.GetProperty("isEnded").GetBoolean(), Is.False);
            Assert.That(root.GetProperty("statusHistory").GetArrayLength(), Is.EqualTo(1));
            Assert.That(root.GetProperty("positionHistoryCount").GetInt32(), Is.EqualTo(1));
            Assert.That(root.GetProperty("linkedHistory").GetProperty("harvestHistoryAvailable").GetBoolean(), Is.False);
        });
    }

    private static void AssertSeededLocation(JsonElement location, SeededPlant seeded)
    {
        Assert.That(location.GetProperty("positionId").GetGuid(), Is.EqualTo(seeded.PositionId));
        Assert.That(location.GetProperty("positionCode").GetInt32(), Is.EqualTo(1));
        Assert.That(location.GetProperty("rowId").GetGuid(), Is.EqualTo(seeded.RowId));
        Assert.That(location.GetProperty("rowName").GetString(), Is.EqualTo("Row 1"));
        Assert.That(location.GetProperty("zoneId").GetGuid(), Is.EqualTo(seeded.ZoneId));
        Assert.That(location.GetProperty("zoneName").GetString(), Is.EqualTo("Zone 1"));
        Assert.That(location.TryGetProperty("rowCode", out _), Is.False);
        Assert.That(location.TryGetProperty("zoneCode", out _), Is.False);
    }

    [Test]
    public async Task GetById_AfterStatusChange_Returns200WithEndStatusAndStatusHistory()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();
        var expectedDate = today.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var changeResp = await PostStatusChangeAsync(seeded.PlantId, owner.Token);
        Assert.That(changeResp.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var response = await GetAsync($"/api/plants/{seeded.PlantId}", owner.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Dead"));
            Assert.That(root.GetProperty("isEnded").GetBoolean(), Is.True);
            Assert.That(root.GetProperty("statusEffectiveDate").GetString(), Is.EqualTo(expectedDate));
            Assert.That(root.GetProperty("statusReason").GetString(), Is.EqualTo("Tree died after flooding."));

            var statusHistory = root.GetProperty("statusHistory");
            Assert.That(statusHistory.GetArrayLength(), Is.EqualTo(2));
            Assert.That(statusHistory[0].GetProperty("status").GetString(), Is.EqualTo("Dead"));
            Assert.That(statusHistory[1].GetProperty("status").GetString(), Is.EqualTo("Active"));
        });
    }

    [Test]
    public async Task GetById_FollowingReplaceLocationHeader_Returns200WithPositionHistory()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var newVarietyId = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services);

        var replaceResp = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, newVarietyId);
        Assert.That(replaceResp.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var location = replaceResp.Headers.Location!.ToString();
        using var replaceDoc = JsonDocument.Parse(await replaceResp.Content.ReadAsStringAsync());
        var newPlantId = replaceDoc.RootElement.GetProperty("id").GetGuid();

        var response = await GetAsync(location, owner.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("id").GetGuid(), Is.EqualTo(newPlantId));
            Assert.That(root.GetProperty("replacesPlantId").GetGuid(), Is.EqualTo(seeded.PlantId));

            var positionHistory = root.GetProperty("positionHistory");
            Assert.That(positionHistory.GetArrayLength(), Is.EqualTo(2));
            Assert.That(positionHistory[0].GetProperty("plantId").GetGuid(), Is.EqualTo(newPlantId));
            Assert.That(positionHistory[0].GetProperty("varietyId").GetGuid(), Is.EqualTo(newVarietyId));
            Assert.That(positionHistory[1].GetProperty("plantId").GetGuid(), Is.EqualTo(seeded.PlantId));
            Assert.That(positionHistory[1].GetProperty("varietyId").GetGuid(), Is.EqualTo(seeded.VarietyId));
            Assert.That(positionHistory[1].GetProperty("varietyName").GetString(), Is.EqualTo("Cam Sanh"));
            Assert.That(positionHistory.EnumerateArray().Any(item => item.TryGetProperty("varietyCode", out _)), Is.False);
            Assert.That(root.GetProperty("positionHistoryCount").GetInt32(), Is.EqualTo(2));
        });
    }

    [Test]
    public async Task GetById_WhenLinkedRecordsExist_Returns200WithTasksInspectionsAndFindings()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();

        await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);
        await PlantSpatialSeeder.SeedInspectionAsync(_factory.Services, seeded, today.AddDays(-1));
        await PlantSpatialSeeder.SeedRoutineCareTasksAsync(_factory.Services, seeded, (CareTaskTargetScope.Plant, today.AddDays(1)));

        var response = await GetAsync($"/api/plants/{seeded.PlantId}", owner.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var linkedHistory = doc.RootElement.GetProperty("linkedHistory");

        Assert.Multiple(() =>
        {
            Assert.That(linkedHistory.GetProperty("careTaskCount").GetInt32(), Is.EqualTo(1));
            Assert.That(linkedHistory.GetProperty("careTasks")[0].GetProperty("taskType").GetString(), Is.EqualTo("RoutineCare"));

            Assert.That(linkedHistory.GetProperty("correctiveTaskCount").GetInt32(), Is.EqualTo(1));
            Assert.That(linkedHistory.GetProperty("correctiveTasks")[0].GetProperty("taskType").GetString(), Is.EqualTo("Corrective"));

            Assert.That(linkedHistory.GetProperty("findingCount").GetInt32(), Is.EqualTo(1));
            var findingId = linkedHistory.GetProperty("findings")[0].GetProperty("id").GetGuid();
            Assert.That(linkedHistory.GetProperty("correctiveTasks")[0].GetProperty("findingId").GetGuid(), Is.EqualTo(findingId));

            Assert.That(linkedHistory.GetProperty("inspectionCount").GetInt32(), Is.EqualTo(1));
            Assert.That(linkedHistory.GetProperty("inspections")[0].GetProperty("result").GetString(), Is.EqualTo("AbnormalityFound"));
        });
    }

    [Test]
    public async Task GetById_WhenNoLinkedHistory_Returns200WithEmptyListsAndHarvestUnavailable()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var response = await GetAsync($"/api/plants/{seeded.PlantId}", owner.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var linkedHistory = doc.RootElement.GetProperty("linkedHistory");

        Assert.Multiple(() =>
        {
            Assert.That(linkedHistory.GetProperty("careTasks").GetArrayLength(), Is.EqualTo(0));
            Assert.That(linkedHistory.GetProperty("careTaskCount").GetInt32(), Is.EqualTo(0));
            Assert.That(linkedHistory.GetProperty("correctiveTasks").GetArrayLength(), Is.EqualTo(0));
            Assert.That(linkedHistory.GetProperty("correctiveTaskCount").GetInt32(), Is.EqualTo(0));
            Assert.That(linkedHistory.GetProperty("inspections").GetArrayLength(), Is.EqualTo(0));
            Assert.That(linkedHistory.GetProperty("inspectionCount").GetInt32(), Is.EqualTo(0));
            Assert.That(linkedHistory.GetProperty("findings").GetArrayLength(), Is.EqualTo(0));
            Assert.That(linkedHistory.GetProperty("findingCount").GetInt32(), Is.EqualTo(0));
            Assert.That(linkedHistory.GetProperty("harvestHistoryAvailable").GetBoolean(), Is.False);
        });
    }

    [Test]
    public async Task GetById_WhenOrchardInactive_Returns200()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, orchardInactive: true);

        var response = await GetAsync($"/api/plants/{seeded.PlantId}", owner.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("id").GetGuid(), Is.EqualTo(seeded.PlantId));
    }

    [Test]
    public async Task GetById_WhenPlantBelongsToAnotherOwner_Returns404PlantNotFound()
    {
        var ownerA = await _client.CreateAndLoginUserAsync(_factory);
        var ownerB = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerA.UserId);

        var response = await GetAsync($"/api/plants/{seeded.PlantId}", ownerB.Token);

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "Plant.NotFound");

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plantExists = await db.Plants.AnyAsync(p => p.Id == seeded.PlantId);
        Assert.That(plantExists, Is.True);
    }

    [Test]
    public async Task GetById_WhenPlantDoesNotExist_Returns404PlantNotFound()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);

        var response = await GetAsync($"/api/plants/{Guid.NewGuid()}", owner.Token);

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "Plant.NotFound");
    }

    [Test]
    public async Task GetById_WithEmptyGuid_Returns400IdRequired()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);

        var response = await GetAsync($"/api/plants/{Guid.Empty}", owner.Token);

        using var doc = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        var validationErrors = doc.RootElement.GetProperty("validationErrors");
        Assert.That(validationErrors[0].GetProperty("code").GetString(), Is.EqualTo("Plant.Id.Required"));
    }

    [Test]
    public async Task GetById_WithoutToken_Returns401()
    {
        var response = await GetAsync($"/api/plants/{Guid.NewGuid()}", null);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
    }

    [Test]
    public async Task GetById_WhenCallerIsCooperativeRepresentative_Returns403()
    {
        var coopUser = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        var response = await GetAsync($"/api/plants/{Guid.NewGuid()}", coopUser.Token);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "Auth.Forbidden");
    }

    [Test]
    public async Task GetPositionHistory_WhenAllPlantsEnded_Returns200WithEndedPlants()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, plantAlreadyEnded: true);

        var response = await GetAsync($"/api/plants/positions/{seeded.PositionId}/history", owner.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            AssertSeededLocation(root.GetProperty("location"), seeded);

            var plants = root.GetProperty("plants");
            Assert.That(plants.GetArrayLength(), Is.EqualTo(1));
            Assert.That(plants[0].GetProperty("plantId").GetGuid(), Is.EqualTo(seeded.PlantId));
            Assert.That(plants[0].GetProperty("varietyId").GetGuid(), Is.EqualTo(seeded.VarietyId));
            Assert.That(plants[0].GetProperty("varietyName").GetString(), Is.EqualTo("Cam Sanh"));
            Assert.That(plants[0].TryGetProperty("varietyCode", out _), Is.False);
            Assert.That(plants[0].GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Removed"));
            Assert.That(root.GetProperty("plantCount").GetInt32(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetPositionHistory_WhenPositionNeverHadPlant_Returns200WithEmptyList()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var position = await PlantSpatialSeeder.SeedPositionWithoutPlantAsync(_factory.Services, owner.UserId);

        var response = await GetAsync($"/api/plants/positions/{position.PositionId}/history", owner.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("plants").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("plantCount").GetInt32(), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetPositionHistory_WhenPositionBelongsToAnotherOwner_Returns404PositionNotFound()
    {
        var ownerA = await _client.CreateAndLoginUserAsync(_factory);
        var ownerB = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerA.UserId);

        var response = await GetAsync($"/api/plants/positions/{seeded.PositionId}/history", ownerB.Token);

        await AssertProblemAsync(response, HttpStatusCode.NotFound, "PlantPosition.NotFound");
    }

    [Test]
    public async Task GetPositionHistory_WithEmptyGuid_Returns400PositionIdRequired()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        using var response = await GetAsync($"/api/plants/positions/{Guid.Empty}/history", owner.Token);
        using var document = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "Common.ValidationFailed");
        Assert.That(document.RootElement.GetProperty("validationErrors").EnumerateArray().Any(error =>
            error.GetProperty("field").GetString() == "positionId" &&
            error.GetProperty("code").GetString() == "Plant.PlantPositionId.Required"), Is.True);
    }

    [Test]
    public async Task GetPositionHistory_WhenPositionDoesNotExist_Returns404PositionNotFound()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        using var response = await GetAsync($"/api/plants/positions/{Guid.NewGuid()}/history", owner.Token);
        using var document = await AssertProblemAsync(response, HttpStatusCode.NotFound, "PlantPosition.NotFound");
    }

    [Test]
    public async Task GetPositionHistory_WithoutToken_Returns401()
    {
        var response = await GetAsync($"/api/plants/positions/{Guid.NewGuid()}/history", null);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "Auth.Unauthorized");
    }

    [Test]
    public async Task GetPositionHistory_WhenCallerIsCooperativeRepresentative_Returns403()
    {
        var coopUser = await _client.CreateAndLoginUserAsync(_factory, Roles.CooperativeRepresentative);

        var response = await GetAsync($"/api/plants/positions/{Guid.NewGuid()}/history", coopUser.Token);

        await AssertProblemAsync(response, HttpStatusCode.Forbidden, "Auth.Forbidden");
    }
}

