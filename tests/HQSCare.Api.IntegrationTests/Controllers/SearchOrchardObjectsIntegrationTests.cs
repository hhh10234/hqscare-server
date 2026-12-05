using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class SearchOrchardObjectsIntegrationTests
{
    private static readonly string[] _searchResultGroups = ["zones", "rows", "positions", "plants", "truncatedTypes"];
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    // The behaviour under test is Vietnamese diacritic matching, so this one variety name is Vietnamese ("Bưởi Diễn"); ADR-015 exception agreed in plan Issues #11.
    private const string _vietnameseVarietyName = "B\u01B0\u1EDFi Di\u1EC5n";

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

    private async Task<HttpResponseMessage> SearchAsync(string? token, string query = "")
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/orchardmap/search" + query);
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
        db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", orchardLegacyCode);
        await db.SaveChangesAsync();
        return orchard.Id;
    }

    private async Task RenameVarietyAsync(Guid varietyId, string name)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var variety = await db.Varieties.SingleAsync(v => v.Id == varietyId);
        variety.Update(name, null);
        await db.SaveChangesAsync();
    }

    [Test]
    public async Task Search_ByVarietyId_Returns200WithPlantsAndPointLocation()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var response = await SearchAsync(owner.Token, $"?varietyId={seeded.VarietyId}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("hasBoundary").GetBoolean(), Is.True);
            Assert.That(root.GetProperty("zones").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("rows").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("positions").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("truncatedTypes").GetArrayLength(), Is.EqualTo(0));

            var plants = root.GetProperty("plants").EnumerateArray().ToList();
            Assert.That(plants, Has.Count.EqualTo(1));

            var plant = plants[0];
            Assert.That(plant.GetProperty("id").GetGuid(), Is.EqualTo(seeded.PlantId));
            Assert.That(plant.GetProperty("zoneId").GetGuid(), Is.EqualTo(seeded.ZoneId));
            Assert.That(plant.GetProperty("zoneName").GetString(), Is.EqualTo("Zone 1"));
            Assert.That(plant.GetProperty("rowId").GetGuid(), Is.EqualTo(seeded.RowId));
            Assert.That(plant.GetProperty("rowName").GetString(), Is.EqualTo("Row 1"));
            Assert.That(plant.TryGetProperty("zoneCode", out _), Is.False);
            Assert.That(plant.TryGetProperty("rowCode", out _), Is.False);
            Assert.That(plant.GetProperty("positionId").GetGuid(), Is.EqualTo(seeded.PositionId));
            Assert.That(plant.GetProperty("positionCode").GetInt32(), Is.EqualTo(1));
            Assert.That(plant.GetProperty("varietyId").GetGuid(), Is.EqualTo(seeded.VarietyId));
            Assert.That(plant.GetProperty("varietyName").GetString(), Is.EqualTo("Cam Sanh"));
            Assert.That(plant.TryGetProperty("varietyCode", out _), Is.False);
            Assert.That(plant.GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Active"));

            var location = plant.GetProperty("location");
            Assert.That(location.GetProperty("type").GetString(), Is.EqualTo("Point"));

            var coordinates = location.GetProperty("coordinates").EnumerateArray().Select(c => c.GetDouble()).ToList();
            Assert.That(coordinates, Has.Count.EqualTo(2));
            Assert.That(coordinates[0], Is.EqualTo(106.15).Within(0.0001));
            Assert.That(coordinates[1], Is.EqualTo(10.15).Within(0.0001));
        });
    }

    [Test]
    public async Task Search_BySearchTerm_ReturnsMatchingZoneAndRowWithGeometry()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var response = await SearchAsync(owner.Token, "?searchTerm=1&objectTypes=Zone&objectTypes=Row");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            var zones = root.GetProperty("zones").EnumerateArray().ToList();
            Assert.That(zones, Has.Count.EqualTo(1));
            Assert.That(zones[0].GetProperty("id").GetGuid(), Is.EqualTo(seeded.ZoneId));
            Assert.That(zones[0].GetProperty("zoneName").GetString(), Is.EqualTo("Zone 1"));
            Assert.That(zones[0].TryGetProperty("zoneCode", out _), Is.False);
            Assert.That(zones[0].GetProperty("polygon").GetProperty("type").GetString(), Is.EqualTo("Polygon"));

            var rows = root.GetProperty("rows").EnumerateArray().ToList();
            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.That(rows[0].GetProperty("id").GetGuid(), Is.EqualTo(seeded.RowId));
            Assert.That(rows[0].GetProperty("rowName").GetString(), Is.EqualTo("Row 1"));
            Assert.That(rows[0].GetProperty("zoneId").GetGuid(), Is.EqualTo(seeded.ZoneId));
            Assert.That(rows[0].GetProperty("zoneName").GetString(), Is.EqualTo("Zone 1"));
            Assert.That(rows[0].TryGetProperty("rowCode", out _), Is.False);
            Assert.That(rows[0].TryGetProperty("zoneCode", out _), Is.False);
            Assert.That(rows[0].GetProperty("line").GetProperty("type").GetString(), Is.EqualTo("LineString"));

            Assert.That(root.GetProperty("positions").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("plants").GetArrayLength(), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Search_BySearchTermWithoutDiacritics_FindsVarietyWithDiacritics()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        await RenameVarietyAsync(seeded.VarietyId, _vietnameseVarietyName);

        var response = await SearchAsync(owner.Token, "?searchTerm=" + Uri.EscapeDataString("buoi dien"));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            var plants = root.GetProperty("plants").EnumerateArray().ToList();
            Assert.That(plants, Has.Count.EqualTo(1));
            Assert.That(plants[0].GetProperty("id").GetGuid(), Is.EqualTo(seeded.PlantId));
            Assert.That(plants[0].GetProperty("varietyName").GetString(), Is.EqualTo(_vietnameseVarietyName));
        });
    }

    [Test]
    public async Task Search_WithRepeatedLifecycleStatuses_ReturnsPlantsOfEitherStatus()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, plantAlreadyEnded: true);

        var responseA = await SearchAsync(owner.Token, "?lifecycleStatuses=Active");
        Assert.That(responseA.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var docA = await ReadJsonAsync(responseA);
        Assert.That(docA.RootElement.GetProperty("plants").GetArrayLength(), Is.EqualTo(0));

        var responseB = await SearchAsync(owner.Token, "?lifecycleStatuses=Active&lifecycleStatuses=Removed");
        Assert.That(responseB.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var docB = await ReadJsonAsync(responseB);
        var rootB = docB.RootElement;

        Assert.Multiple(() =>
        {
            var plants = rootB.GetProperty("plants").EnumerateArray().ToList();
            Assert.That(plants, Has.Count.EqualTo(1));
            Assert.That(plants[0].GetProperty("lifecycleStatus").GetString(), Is.EqualTo("Removed"));

            var coordinates = plants[0].GetProperty("location").GetProperty("coordinates").EnumerateArray().Select(c => c.GetDouble()).ToList();
            Assert.That(coordinates, Has.Count.EqualTo(2));
            Assert.That(coordinates[0], Is.EqualTo(106.15).Within(0.0001));
            Assert.That(coordinates[1], Is.EqualTo(10.15).Within(0.0001));
        });
    }

    [Test]
    public async Task Search_WhenNothingMatches_Returns200WithEmptyGroups()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        var response = await SearchAsync(owner.Token, "?searchTerm=XYZ123");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("hasBoundary").GetBoolean(), Is.True);
            Assert.That(root.GetProperty("zones").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("rows").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("positions").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("plants").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("truncatedTypes").GetArrayLength(), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Search_DoesNotReturnAnotherOwnersObjects()
    {
        var ownerA = await _client.CreateAndLoginUserAsync(_factory);
        var seededA = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerA.UserId);

        var ownerB = await _client.CreateAndLoginUserAsync(_factory);
        var seededB = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerB.UserId);

        var responseB = await SearchAsync(ownerB.Token, "?searchTerm=1");
        Assert.That(responseB.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var docB = await ReadJsonAsync(responseB);
        var rootB = docB.RootElement;

        Assert.Multiple(() =>
        {
            var zones = rootB.GetProperty("zones").EnumerateArray().ToList();
            Assert.That(zones, Has.Count.EqualTo(1));

            var rows = rootB.GetProperty("rows").EnumerateArray().ToList();
            Assert.That(rows, Has.Count.EqualTo(1));

            var positions = rootB.GetProperty("positions").EnumerateArray().ToList();
            Assert.That(positions, Has.Count.EqualTo(1));
            Assert.That(positions[0].GetProperty("id").GetGuid(), Is.EqualTo(seededB.PositionId));

            Assert.That(positions.All(p => p.GetProperty("id").GetGuid() != seededA.PositionId), Is.True);

            var plants = rootB.GetProperty("plants").EnumerateArray().ToList();
            Assert.That(plants.All(p => p.GetProperty("id").GetGuid() != seededA.PlantId), Is.True);
        });

        var responseForeignVariety = await SearchAsync(ownerB.Token, $"?varietyId={seededA.VarietyId}");
        Assert.That(responseForeignVariety.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var docForeign = await ReadJsonAsync(responseForeignVariety);
        Assert.That(docForeign.RootElement.GetProperty("plants").GetArrayLength(), Is.EqualTo(0));
    }

    [Test]
    public async Task Search_WhenBoundaryNotConfigured_Returns200WithHasBoundaryFalse()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        await SeedOrchardWithoutBoundaryAsync(owner.UserId);

        var response = await SearchAsync(owner.Token, "?searchTerm=ROW");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("hasBoundary").GetBoolean(), Is.False);
            Assert.That(root.GetProperty("zones").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("rows").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("positions").GetArrayLength(), Is.EqualTo(0));
            Assert.That(root.GetProperty("plants").GetArrayLength(), Is.EqualTo(0));
        });
    }

    [Test]
    public async Task Search_WhenOwnerHasNoOrchard_Returns404NotFoundForOwner()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);

        var response = await SearchAsync(owner.Token, "?searchTerm=ROW");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));

        using var doc = await ReadJsonAsync(response);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("MemberOrchard.NotFoundForOwner"));
    }

    [Test]
    public async Task Search_WhenCallerIsCooperativeRepresentative_Returns403()
    {
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        var response = await SearchAsync(adminToken, "?searchTerm=ROW");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));

        using var doc = await ReadJsonAsync(response);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Forbidden"));
    }

    [Test]
    public async Task Search_WithoutToken_Returns401()
    {
        var response = await SearchAsync(null);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));

        using var doc = await ReadJsonAsync(response);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Unauthorized"));
    }

    [Test]
    public async Task Search_WithoutCriteria_Returns400SearchTermRequired()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);

        var response = await SearchAsync(owner.Token, "");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

            var validationErrors = root.GetProperty("validationErrors").EnumerateArray().ToList();
            Assert.That(validationErrors.Any(e =>
                e.GetProperty("code").GetString() == "OrchardMap.SearchTerm.Required" &&
                e.GetProperty("field").GetString() == "searchTerm"), Is.True);
        });
    }

    [Test]
    public async Task Search_WithUnknownLifecycleStatusName_Returns400InvalidInputType()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);

        var response = await SearchAsync(owner.Token, "?lifecycleStatuses=Diseased");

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

    [TestCase("?objectTypes=Plant", "OrchardMap.SearchTerm.Required", "searchTerm")]
    [TestCase("?searchTerm=%20%20", "OrchardMap.SearchTerm.Required", "searchTerm")]
    [TestCase("?zoneId=not-a-guid", "Common.InvalidInputType", "zoneId")]
    [TestCase("?rowId=not-a-guid", "Common.InvalidInputType", "rowId")]
    [TestCase("?varietyId=not-a-guid", "Common.InvalidInputType", "varietyId")]
    [TestCase("?searchTerm=tree&objectTypes=Unknown", "Common.InvalidInputType", "objectTypes")]
    [TestCase("?lifecycleStatuses=999", "Common.InvalidInputType", "lifecycleStatuses")]
    [TestCase("?searchTerm=tree&objectTypes=999", "Common.InvalidInputType", "objectTypes")]
    public async Task Search_WithInvalidCriteria_ReturnsFieldProblemDetails(string query, string code, string field)
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        using var response = await SearchAsync(owner.Token, query);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;
        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
            Assert.That(root.GetProperty("traceId").GetString(), Does.Match("^[0-9a-f]{32}$"));
            Assert.That(root.GetProperty("errors").EnumerateObject().Any(p => p.Name.StartsWith(field, StringComparison.Ordinal)), Is.True);
            Assert.That(root.GetProperty("validationErrors").EnumerateArray().Any(e =>
                e.GetProperty("code").GetString() == code &&
                e.GetProperty("field").GetString()!.StartsWith(field, StringComparison.Ordinal)), Is.True);
        });
    }

    [TestCase("zoneId")]
    [TestCase("rowId")]
    [TestCase("varietyId")]
    public async Task Search_WithEmptyGuidFilter_Returns200EmptyGroups(string field)
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        using var response = await SearchAsync(owner.Token, $"?{field}={Guid.Empty}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = await ReadJsonAsync(response);
        Assert.Multiple(() =>
        {
            Assert.That(doc.RootElement.GetProperty("hasBoundary").GetBoolean(), Is.True);
            foreach (var group in _searchResultGroups)
            {
                Assert.That(doc.RootElement.GetProperty(group).GetArrayLength(), Is.Zero, group);
            }
        });
    }

    [Test]
    public async Task Search_WhenOrchardInactive_Returns200WithOwnedPlant()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, orchardInactive: true);
        using var response = await SearchAsync(owner.Token, $"?varietyId={seeded.VarietyId}");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        using var doc = await ReadJsonAsync(response);
        Assert.That(doc.RootElement.GetProperty("plants").EnumerateArray().Select(p => p.GetProperty("id").GetGuid()),
            Is.EqualTo(new[] { seeded.PlantId }));
    }

    [Test]
    public async Task Search_WithTooLongSearchTerm_Returns400SearchTermTooLong()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var longSearchTerm = new string('a', 101);

        var response = await SearchAsync(owner.Token, "?searchTerm=" + longSearchTerm);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));

        using var doc = await ReadJsonAsync(response);
        var root = doc.RootElement;

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

            var validationErrors = root.GetProperty("validationErrors").EnumerateArray().ToList();
            Assert.That(validationErrors.Any(e => e.GetProperty("code").GetString() == "Common.SearchTerm.TooLong"), Is.True);
        });
    }
}
