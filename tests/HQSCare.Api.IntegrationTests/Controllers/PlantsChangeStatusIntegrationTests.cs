using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Time;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class PlantsChangeStatusIntegrationTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);

    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;
    private DateOnly _today;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new CustomWebApplicationFactory();
    }

    [SetUp]
    public void SetUp()
    {
        _client = _factory.CreateClient();
        _today = VietnamTime.GetToday(TimeProvider.System);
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

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2) =>
        GeometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);

    private async Task<(Guid PlantId, Guid PositionId, Guid VarietyId, DateOnly PlantingDate)> SeedActivePlantAsync(Guid ownerId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var orchard = MemberOrchard.Create($"VO-{suffix}", "Plant Status Orchard", "Address", 1000m, ownerId: ownerId);
        orchard.UpdateBoundary(CreatePolygon(106.0, 10.0, 106.5, 10.5));
        await db.MemberOrchards.AddAsync(orchard);

        var fruitType = FruitType.Create($"FT-{suffix}", "Orange");
        await db.FruitTypes.AddAsync(fruitType);

        var variety = Variety.Create(fruitType.Id, $"VR-{suffix}", "Sanh Orange");
        await db.Varieties.AddAsync(variety);

        var zone = Zone.Create(orchard.Id, "ZN-01", "Zone 1", CreatePolygon(106.1, 10.1, 106.3, 10.3));
        await db.Zones.AddAsync(zone);

        var row = PlantingRow.Create(zone.Id, "ROW-01", "Row 1", GeometryFactory.CreateLineString([
            new Coordinate(106.12, 10.12),
            new Coordinate(106.28, 10.28)
        ]));
        await db.PlantingRows.AddAsync(row);

        var position = PlantPosition.Create(row.Id, 1, GeometryFactory.CreatePoint(new Coordinate(106.15, 10.15)));
        await db.PlantPositions.AddAsync(position);

        var plantingDate = _today.AddDays(-30);
        var plant = Plant.Create(position.Id, variety.Id, plantingDate, _today).Value;
        await db.Plants.AddAsync(plant);

        await db.SaveChangesAsync();
        return (plant.Id, position.Id, variety.Id, plantingDate);
    }

    private async Task<HttpResponseMessage> PutStatusAsync(Guid plantId, string? token, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, $"/api/plants/{plantId}/status")
        {
            Content = JsonContent.Create(body)
        };

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await _client.SendAsync(request);
    }

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private async Task<(Plant Plant, List<ChangeHistory> Histories)> LoadAsync(Guid plantId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == plantId);
        var histories = await db.ChangeHistories.AsNoTracking().Where(h => h.EntityId == plantId).ToListAsync();
        return (plant, histories);
    }

    private static async Task<JsonElement> ReadProblemAsync(HttpResponseMessage response)
    {
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        var json = await response.Content.ReadFromJsonAsync<JsonDocument>();
        Assert.That(json, Is.Not.Null);
        return json!.RootElement;
    }

    private async Task AssertUnchangedAsync(Guid plantId, DateOnly plantingDate)
    {
        var (plant, histories) = await LoadAsync(plantId);
        Assert.Multiple(() =>
        {
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(plantingDate));
            Assert.That(plant.StatusReason, Is.Null);
            Assert.That(histories, Is.Empty, "A failed status change must not leave ChangeHistory rows.");
        });
    }

    [TestCase("Dead")]
    [TestCase("Removed")]
    [TestCase("Ended")]
    public async Task ChangeStatus_WhenOwnerEndsActivePlant_Returns200AndPersistsStatusWithHistory(string status)
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedActivePlantAsync(owner.UserId);
        var effectiveDate = _today.AddDays(-1);

        var response = await PutStatusAsync(seeded.PlantId, owner.Token,
            new { status, effectiveDate = Iso(effectiveDate), reason = "Killed by frost" });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync(), Is.Empty);

        var (plant, histories) = await LoadAsync(seeded.PlantId);
        Assert.That(histories, Has.Count.EqualTo(1));
        var history = histories[0];
        Assert.Multiple(() =>
        {
            Assert.That(plant.LifecycleStatus.ToString(), Is.EqualTo(status));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(effectiveDate));
            Assert.That(plant.StatusReason, Is.EqualTo("Killed by frost"));

            Assert.That(history.EntityType, Is.EqualTo("Plant"));
            Assert.That(history.Action, Is.EqualTo("StatusChange"));
            Assert.That(history.ChangedBy, Is.EqualTo(owner.UserId));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(history.Reason, Is.EqualTo("Killed by frost"));
            Assert.That(history.OldValues, Does.Contain("\"LifecycleStatus\":\"Active\""));
            Assert.That(history.NewValues, Does.Contain($"\"LifecycleStatus\":\"{status}\""));
        });
    }

    [Test]
    public async Task ChangeStatus_AfterPlantEnded_PositionAcceptsNewActivePlant()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedActivePlantAsync(owner.UserId);

        var response = await PutStatusAsync(seeded.PlantId, owner.Token,
            new { status = "Removed", effectiveDate = Iso(_today), reason = "Cut down" });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var newPlant = Plant.Create(seeded.PositionId, seeded.VarietyId, _today, _today).Value;
        await db.Plants.AddAsync(newPlant);

        Assert.That(async () => await db.SaveChangesAsync(), Throws.Nothing,
            "GBR-37: once the plant has ended, its position must accept a new current plant.");
    }

    [Test]
    public async Task ChangeStatus_WhenPlantAlreadyEnded_Returns409CannotChangeTerminalPlant()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedActivePlantAsync(owner.UserId);
        var first = await PutStatusAsync(seeded.PlantId, owner.Token,
            new { status = "Dead", effectiveDate = Iso(_today), reason = "Died" });
        Assert.That(first.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var response = await PutStatusAsync(seeded.PlantId, owner.Token,
            new { status = "Removed", effectiveDate = Iso(_today), reason = "Removed afterwards" });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var problem = await ReadProblemAsync(response);
        var (plant, histories) = await LoadAsync(seeded.PlantId);
        Assert.Multiple(() =>
        {
            Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.CannotChangeTerminalPlant"));
            Assert.That(problem.GetProperty("traceId").GetString(), Has.Length.EqualTo(32));
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(histories, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task ChangeStatus_WhenEffectiveDateBeforePlantingDate_Returns409StatusDateBeforePlanting()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedActivePlantAsync(owner.UserId);

        var response = await PutStatusAsync(seeded.PlantId, owner.Token,
            new { status = "Dead", effectiveDate = Iso(seeded.PlantingDate.AddDays(-1)), reason = "Died" });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var problem = await ReadProblemAsync(response);
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.StatusDateBeforePlanting"));
        await AssertUnchangedAsync(seeded.PlantId, seeded.PlantingDate);
    }

    [Test]
    public async Task ChangeStatus_WhenPlantBelongsToAnotherOwner_Returns404AndLeavesPlantUnchanged()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var otherOwner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedActivePlantAsync(owner.UserId);

        var response = await PutStatusAsync(seeded.PlantId, otherOwner.Token,
            new { status = "Dead", effectiveDate = Iso(_today), reason = "Not my plant" });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var problem = await ReadProblemAsync(response);
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.NotFound"));
        await AssertUnchangedAsync(seeded.PlantId, seeded.PlantingDate);
    }

    [Test]
    public async Task ChangeStatus_WhenPlantDoesNotExist_Returns404()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);

        var response = await PutStatusAsync(Guid.NewGuid(), owner.Token,
            new { status = "Dead", effectiveDate = Iso(_today), reason = "Unknown plant" });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        var problem = await ReadProblemAsync(response);
        Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.NotFound"));
    }

    private static IEnumerable<TestCaseData> InvalidBodies()
    {
        yield return new TestCaseData("missing-reason", "reason", "Plant.Reason.Required");
        yield return new TestCaseData("blank-reason", "reason", "Plant.Reason.Required");
        yield return new TestCaseData("missing-status", "status", "Plant.Status.Required");
        yield return new TestCaseData("active-status", "status", "Plant.Status.InvalidValue");
        yield return new TestCaseData("missing-date", "effectiveDate", "Plant.EffectiveDate.Required");
        yield return new TestCaseData("future-date", "effectiveDate", "Plant.EffectiveDate.OutOfRange");
    }

    private object BuildInvalidBody(string kind) => kind switch
    {
        "missing-reason" => new { status = "Dead", effectiveDate = Iso(_today) },
        "blank-reason" => new { status = "Dead", effectiveDate = Iso(_today), reason = "   " },
        "missing-status" => new { effectiveDate = Iso(_today), reason = "Died" },
        "active-status" => new { status = "Active", effectiveDate = Iso(_today), reason = "Died" },
        "missing-date" => new { status = "Dead", reason = "Died" },
        "future-date" => new { status = "Dead", effectiveDate = Iso(_today.AddDays(1)), reason = "Died" },
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown invalid body kind."),
    };

    [TestCaseSource(nameof(InvalidBodies))]
    public async Task ChangeStatus_WhenRequestInvalid_Returns400WithFieldCode(string kind, string field, string code)
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedActivePlantAsync(owner.UserId);

        var response = await PutStatusAsync(seeded.PlantId, owner.Token, BuildInvalidBody(kind));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var problem = await ReadProblemAsync(response);
        var validationErrors = problem.GetProperty("validationErrors").EnumerateArray().ToList();
        Assert.Multiple(() =>
        {
            Assert.That(problem.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
            Assert.That(
                validationErrors.Any(e => e.GetProperty("field").GetString() == field && e.GetProperty("code").GetString() == code),
                Is.True,
                $"Expected validation error {code} on field {field}.");
        });
        await AssertUnchangedAsync(seeded.PlantId, seeded.PlantingDate);
    }

    [Test]
    public async Task ChangeStatus_WhenCooperativeRepresentative_Returns403()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedActivePlantAsync(owner.UserId);
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        var response = await PutStatusAsync(seeded.PlantId, adminToken,
            new { status = "Dead", effectiveDate = Iso(_today), reason = "Not an owner" });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        await AssertUnchangedAsync(seeded.PlantId, seeded.PlantingDate);
    }

    [Test]
    public async Task ChangeStatus_WhenUnauthenticated_Returns401()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedActivePlantAsync(owner.UserId);

        var response = await PutStatusAsync(seeded.PlantId, null,
            new { status = "Dead", effectiveDate = Iso(_today), reason = "Anonymous" });

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        await AssertUnchangedAsync(seeded.PlantId, seeded.PlantingDate);
    }
}
