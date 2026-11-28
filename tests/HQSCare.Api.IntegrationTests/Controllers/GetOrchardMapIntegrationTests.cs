using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class GetOrchardMapIntegrationTests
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

    private async Task<HttpResponseMessage> GetMapAsync(string? token, string query = "")
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/orchardmap" + query);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await _client.SendAsync(request);
    }

    private static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        return JsonDocument.Parse(body);
    }

    private async Task<Guid> SeedOrchardWithoutBoundaryAsync(Guid ownerId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var orchardLegacyCode = $"ORC_{suffix}".Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create($"Orchard {suffix}", $"Address {suffix}", ownerId: ownerId);
        db.MemberOrchards.Add(orchard);
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;
        await db.SaveChangesAsync();
        return orchard.Id;
    }

    private async Task<Guid> SeedDueCorrectiveTaskAsync(SeededPlant seeded)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = PlantSpatialSeeder.VietnamToday();

        var plant = await db.Plants
            .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
            .SingleAsync(p => p.Id == seeded.PlantId);

        var findingResult = Finding.Create(seeded.OrchardId, today, InspectionScope.Plant, "Leaf spots observed.",
            affectedPlantId: plant.Id, affectedPlant: plant);
        Assert.That(findingResult.IsSuccess, Is.True);
        var finding = findingResult.Value;

        var taskResult = CareTask.CreateCorrective(seeded.OrchardId, finding.Id, "Spray fungicide.",
            CareTaskTargetScope.Plant, today, finding: finding,
            targetPlantId: plant.Id, targetPlant: plant);
        Assert.That(taskResult.IsSuccess, Is.True);
        var task = taskResult.Value;

        db.Findings.Add(finding);
        db.CareTasks.Add(task);
        await db.SaveChangesAsync();

        return task.Id;
    }

    [Test]
    public async Task GetMap_WhenOwnerHasSpatialData_Returns200WithAllLayersAndGeoJson()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var response = await GetMapAsync(owner.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("orchardId").GetGuid(), Is.EqualTo(seeded.OrchardId));
            Assert.That(root.GetProperty("status").GetString(), Is.EqualTo("Active"));
            Assert.That(root.GetProperty("hasBoundary").GetBoolean(), Is.True);

            var boundary = root.GetProperty("boundary");
            Assert.That(boundary.GetProperty("type").GetString(), Is.EqualTo("Polygon"));
            var firstCoordinate = boundary.GetProperty("coordinates")[0][0];
            Assert.That(firstCoordinate[0].GetDouble(), Is.EqualTo(106.0).Within(0.0001));
            Assert.That(firstCoordinate[1].GetDouble(), Is.EqualTo(10.0).Within(0.0001));

            var zones = root.GetProperty("zones").EnumerateArray().ToList();
            Assert.That(zones, Has.Count.EqualTo(1));
            Assert.That(zones[0].GetProperty("polygon").GetProperty("type").GetString(), Is.EqualTo("Polygon"));

            var rows = root.GetProperty("rows").EnumerateArray().ToList();
            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.That(rows[0].GetProperty("line").GetProperty("type").GetString(), Is.EqualTo("LineString"));

            var position = root.GetProperty("positions").EnumerateArray()
                .Single(p => p.GetProperty("id").GetGuid() == seeded.PositionId);
            var location = position.GetProperty("location");
            Assert.That(location.GetProperty("type").GetString(), Is.EqualTo("Point"));
            var coords = location.GetProperty("coordinates");
            Assert.That(coords[0].GetDouble(), Is.EqualTo(106.15).Within(0.0001));
            Assert.That(coords[1].GetDouble(), Is.EqualTo(10.15).Within(0.0001));

            var currentPlant = position.GetProperty("currentPlant");
            Assert.That(currentPlant.GetProperty("id").GetGuid(), Is.EqualTo(seeded.PlantId));
            Assert.That(currentPlant.GetProperty("varietyName").GetString(), Is.EqualTo("Cam Sanh"));
            Assert.That(currentPlant.GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Active"));

            Assert.That(root.GetProperty("truncatedLayers").GetArrayLength(), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetMap_WithLayersFilter_ReturnsOnlyRequestedLayers()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var response = await GetMapAsync(owner.Token, "?layers=Zones&layers=Positions");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("hasBoundary").GetBoolean(), Is.True);
            Assert.That(root.GetProperty("boundary").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(root.GetProperty("rows").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("zones").GetArrayLength(), Is.EqualTo(1));
            Assert.That(root.GetProperty("positions").GetArrayLength(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetMap_WithArea_ReturnsOnlyObjectsInArea()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        // Outside zones but inside boundary
        var responseOutside = await GetMapAsync(owner.Token, "?minLongitude=106.35&minLatitude=10.35&maxLongitude=106.45&maxLatitude=10.45");
        Assert.That(responseOutside.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var docOutside = await ReadJsonAsync(responseOutside);
        var rootOutside = docOutside.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(rootOutside.GetProperty("boundary").ValueKind, Is.Not.EqualTo(JsonValueKind.Null));
            Assert.That(rootOutside.GetProperty("zones").GetArrayLength(), Is.EqualTo(0));
            Assert.That(rootOutside.GetProperty("rows").GetArrayLength(), Is.EqualTo(0));
            Assert.That(rootOutside.GetProperty("positions").GetArrayLength(), Is.EqualTo(0));
        });

        // Covering the seeded layout
        var responseInside = await GetMapAsync(owner.Token, "?minLongitude=106.1&minLatitude=10.1&maxLongitude=106.2&maxLatitude=10.2");
        Assert.That(responseInside.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var docInside = await ReadJsonAsync(responseInside);
        var rootInside = docInside.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(rootInside.GetProperty("zones").GetArrayLength(), Is.EqualTo(1));
            Assert.That(rootInside.GetProperty("rows").GetArrayLength(), Is.EqualTo(1));
            Assert.That(rootInside.GetProperty("positions").GetArrayLength(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetMap_WhenDueTaskAndOpenFinding_ReturnsIndicators()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        await SeedDueCorrectiveTaskAsync(seeded);

        var response = await GetMapAsync(owner.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        var position = root.GetProperty("positions").EnumerateArray()
            .Single(p => p.GetProperty("id").GetGuid() == seeded.PositionId);
        var zone = root.GetProperty("zones").EnumerateArray().First();
        var row = root.GetProperty("rows").EnumerateArray().First();

        Assert.Multiple(() =>
        {
            Assert.That(position.GetProperty("careAttentionCount").GetInt32(), Is.EqualTo(1));
            Assert.That(position.GetProperty("unresolvedFindingCount").GetInt32(), Is.EqualTo(1));

            Assert.That(zone.GetProperty("careAttentionCount").GetInt32(), Is.EqualTo(0));
            Assert.That(zone.GetProperty("unresolvedFindingCount").GetInt32(), Is.EqualTo(0));

            Assert.That(row.GetProperty("careAttentionCount").GetInt32(), Is.EqualTo(0));
            Assert.That(row.GetProperty("unresolvedFindingCount").GetInt32(), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetMap_WhenTaskNotYetDue_CountsOnlyUnresolvedFinding()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);

        var response = await GetMapAsync(owner.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        var position = root.GetProperty("positions").EnumerateArray()
            .Single(p => p.GetProperty("id").GetGuid() == seeded.PositionId);

        Assert.Multiple(() =>
        {
            Assert.That(position.GetProperty("careAttentionCount").GetInt32(), Is.EqualTo(0));
            Assert.That(position.GetProperty("unresolvedFindingCount").GetInt32(), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetMap_WhenBoundaryNotConfigured_Returns200WithNoSpatialData()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var orchardId = await SeedOrchardWithoutBoundaryAsync(owner.UserId);

        var response = await GetMapAsync(owner.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("orchardId").GetGuid(), Is.EqualTo(orchardId));
            Assert.That(root.GetProperty("hasBoundary").GetBoolean(), Is.False);
            Assert.That(root.GetProperty("boundary").ValueKind, Is.EqualTo(JsonValueKind.Null));
            Assert.That(root.GetProperty("zones").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("rows").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("positions").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("truncatedLayers").GetArrayLength(), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task GetMap_DoesNotReturnAnotherOwnersObjects()
    {
        var ownerA = await _client.CreateAndLoginUserAsync(_factory);
        var seededA = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerA.UserId);

        var ownerB = await _client.CreateAndLoginUserAsync(_factory);
        var seededB = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerB.UserId);

        var response = await GetMapAsync(ownerB.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("orchardId").GetGuid(), Is.EqualTo(seededB.OrchardId));

            var positions = root.GetProperty("positions").EnumerateArray().ToList();
            Assert.That(positions, Has.Count.EqualTo(1));
            Assert.That(positions[0].GetProperty("id").GetGuid(), Is.EqualTo(seededB.PositionId));
            Assert.That(positions.All(p => p.GetProperty("id").GetGuid() != seededA.PositionId), Is.True);

            Assert.That(root.GetProperty("zones").GetArrayLength(), Is.EqualTo(1), "Owner B must see only the zone of B's own orchard.");
            Assert.That(root.GetProperty("rows").GetArrayLength(), Is.EqualTo(1), "Owner B must see only the row of B's own orchard.");
        });
    }

    [Test]
    public async Task GetMap_WhenOwnerHasNoOrchard_Returns404NotFoundForOwner()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);

        var response = await GetMapAsync(owner.Token);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        using var doc = await ReadJsonAsync(response);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("MemberOrchard.NotFoundForOwner"));
    }

    [Test]
    public async Task GetMap_WhenCallerIsCooperativeRepresentative_Returns403()
    {
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        var response = await GetMapAsync(adminToken);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        using var doc = await ReadJsonAsync(response);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Forbidden"));
    }

    [Test]
    public async Task GetMap_WithoutToken_Returns401()
    {
        var response = await GetMapAsync(null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        using var doc = await ReadJsonAsync(response);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Unauthorized"));
    }

    [Test]
    public async Task GetMap_WithUnknownLayerName_Returns400InvalidInputType()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var response = await GetMapAsync(owner.Token, "?layers=Trees");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

            var validationErrors = root.GetProperty("validationErrors").EnumerateArray().ToList();
            Assert.That(validationErrors.Any(e => e.GetProperty("code").GetString() == "Common.InvalidInputType"), Is.True);
        });
    }

    [Test]
    public async Task GetMap_WithIncompleteArea_Returns400Required()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var response = await GetMapAsync(owner.Token, "?minLongitude=106.1");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

            var codes = root.GetProperty("validationErrors").EnumerateArray()
                .Select(e => e.GetProperty("code").GetString())
                .ToList();

            Assert.That(codes, Does.Contain("OrchardMap.MinLatitude.Required"));
            Assert.That(codes, Does.Contain("OrchardMap.MaxLongitude.Required"));
            Assert.That(codes, Does.Contain("OrchardMap.MaxLatitude.Required"));
        });
    }
}

