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
public class ChangePlantStatusIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);

    private sealed record SeededPlant(Guid OrchardId, Guid PositionId, Guid PlantId, Guid VarietyId, DateOnly PlantingDate);

    private static DateOnly VietnamToday() => TimeProvider.System.GetVietnamToday();

    private static Polygon Square(double x1, double y1, double x2, double y2) =>
        _geometryFactory.CreatePolygon([
            new Coordinate(x1, y1), new Coordinate(x2, y1), new Coordinate(x2, y2),
            new Coordinate(x1, y2), new Coordinate(x1, y1)
        ]);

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

    private async Task<SeededPlant> SeedPlantAsync(
        Guid ownerId,
        bool orchardInactive = false,
        bool plantAlreadyEnded = false)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var today = VietnamToday();
        var plantingDate = today.AddDays(-30);

        var orchard = MemberOrchard.Create($"ORC_{suffix}", $"Orchard {suffix}", $"Address {suffix}", ownerId: ownerId);
        orchard.UpdateBoundary(Square(106.0, 10.0, 106.5, 10.5));
        if (orchardInactive)
        {
            orchard.Deactivate("Suspended by cooperative.");
        }

        var fruitType = FruitType.Create($"FT{suffix}", "Cam");
        var variety = Variety.Create(fruitType.Id, $"VR{suffix}", "Cam Sanh");
        var zone = Zone.Create(orchard.Id, "ZN-01", "Zone 1", Square(106.1, 10.1, 106.3, 10.3));
        var row = PlantingRow.Create(zone.Id, "ROW-01", "Row 1",
            _geometryFactory.CreateLineString([new Coordinate(106.12, 10.12), new Coordinate(106.28, 10.28)]));
        var position = PlantPosition.Create(row.Id, 1, _geometryFactory.CreatePoint(new Coordinate(106.15, 10.15)));
        var plant = Plant.Create(position.Id, variety.Id, plantingDate, today).Value;
        if (plantAlreadyEnded)
        {
            plant.EndPlant(PlantLifecycleStatus.Removed, today.AddDays(-5), "Removed earlier.", today);
        }

        db.MemberOrchards.Add(orchard);
        db.FruitTypes.Add(fruitType);
        db.Varieties.Add(variety);
        db.Zones.Add(zone);
        db.PlantingRows.Add(row);
        db.PlantPositions.Add(position);
        db.Plants.Add(plant);
        await db.SaveChangesAsync();

        return new SeededPlant(orchard.Id, position.Id, plant.Id, variety.Id, plantingDate);
    }

    private async Task<Guid> SeedOpenCorrectiveTaskAsync(SeededPlant seeded)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = VietnamToday();

        var plant = await db.Plants
            .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
            .SingleAsync(p => p.Id == seeded.PlantId);

        var finding = Finding.Create(seeded.OrchardId, today, InspectionScope.Plant, "Leaf spots observed.",
            affectedPlantId: plant.Id, affectedPlant: plant).Value;
        var task = CareTask.CreateCorrective(seeded.OrchardId, finding.Id, "Spray fungicide.",
            CareTaskTargetScope.Plant, today.AddDays(2), finding: finding,
            targetPlantId: plant.Id, targetPlant: plant).Value;

        db.Findings.Add(finding);
        db.CareTasks.Add(task);
        await db.SaveChangesAsync();
        return task.Id;
    }

    private async Task<HttpResponseMessage> PostChangeStatusAsync(
        Guid plantId,
        string? token,
        string? newStatus,
        DateOnly? effectiveDate,
        string? reason = "Tree died after flooding.",
        bool confirmOpenTasks = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/plants/{plantId}/status-changes")
        {
            Content = JsonContent.Create(new
            {
                newStatus,
                effectiveDate = effectiveDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                reason,
                confirmOpenTasks
            })
        };
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await _client.SendAsync(request);
    }

    [Test]
    public async Task ChangeStatus_WhenOwnerMarksPlantDead_Returns200AndPersistsStatusAndHistory()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedPlantAsync(owner.UserId);
        var today = VietnamToday();
        var effectiveDate = today.AddDays(-1);
        const string reason = "Tree died after flooding.";

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", effectiveDate, reason);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        var content = await response.Content.ReadAsStringAsync();
        Assert.That(content, Is.Empty);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        Assert.Multiple(() =>
        {
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(plant.StatusEffectiveDate, Is.EqualTo(effectiveDate));
            Assert.That(plant.StatusReason, Is.EqualTo(reason));
        });

        var histories = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == seeded.PlantId && h.EntityType == "Plant")
            .ToListAsync();
        Assert.That(histories, Has.Count.EqualTo(1));
        var history = histories[0];
        Assert.Multiple(() =>
        {
            Assert.That(history.Action, Is.EqualTo("StatusChange"));
            Assert.That(history.ChangedBy, Is.EqualTo(owner.UserId));
            Assert.That(history.Reason, Is.EqualTo(reason));
            Assert.That(history.ActorType, Is.EqualTo(ActorType.User));
        });
    }

    [Test]
    public async Task ChangeStatus_AfterPlantEnded_AllowsNewActivePlantAtSamePosition()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedPlantAsync(owner.UserId);
        var today = VietnamToday();
        var response = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", today.AddDays(-1));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Act & Assert
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var newPlant = Plant.Create(seeded.PositionId, seeded.VarietyId, today, today).Value;
        db.Plants.Add(newPlant);
        Assert.DoesNotThrowAsync(async () => await db.SaveChangesAsync());
    }

    [Test]
    public async Task ChangeStatus_WhenPlantBelongsToAnotherOwner_Returns404()
    {
        // Arrange
        var ownerA = await _client.CreateAndLoginUserAsync(_factory);
        var ownerB = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedPlantAsync(ownerA.UserId);

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, ownerB.Token, "Dead", VietnamToday().AddDays(-1));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.NotFound"));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
    }

    [Test]
    public async Task ChangeStatus_WhenPlantDoesNotExist_Returns404()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var nonExistentId = Guid.NewGuid();

        // Act
        var response = await PostChangeStatusAsync(nonExistentId, owner.Token, "Dead", VietnamToday().AddDays(-1));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.NotFound"));
    }

    [Test]
    public async Task ChangeStatus_WhenCallerIsCooperativeRepresentative_Returns403()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedPlantAsync(owner.UserId);
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, adminToken, "Dead", VietnamToday().AddDays(-1));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Forbidden"));
    }

    [Test]
    public async Task ChangeStatus_WithoutToken_Returns401()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedPlantAsync(owner.UserId);

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, token: null, "Dead", VietnamToday().AddDays(-1));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Unauthorized"));
    }

    [Test]
    public async Task ChangeStatus_WhenPlantAlreadyEnded_Returns409CannotChangeTerminalPlant()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedPlantAsync(owner.UserId, plantAlreadyEnded: true);

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", VietnamToday().AddDays(-1));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.CannotChangeTerminalPlant"));
    }

    [Test]
    public async Task ChangeStatus_WhenOrchardInactive_Returns409OrchardInactive()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedPlantAsync(owner.UserId, orchardInactive: true);

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", VietnamToday().AddDays(-1));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("MemberOrchard.OrchardInactive"));
    }

    [Test]
    public async Task ChangeStatus_WhenOpenTaskAndNotConfirmed_Returns409WithOpenTasks()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedPlantAsync(owner.UserId);
        var taskId = await SeedOpenCorrectiveTaskAsync(seeded);
        var today = VietnamToday();

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", today.AddDays(-1), confirmOpenTasks: false);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.OpenTasksNotConfirmed"));

        var openTasks = root.GetProperty("openTasks");
        Assert.That(openTasks.GetArrayLength(), Is.EqualTo(1));
        var taskJson = openTasks[0];
        Assert.Multiple(() =>
        {
            Assert.That(taskJson.GetProperty("id").GetGuid(), Is.EqualTo(taskId));
            Assert.That(taskJson.GetProperty("taskType").GetString(), Is.EqualTo("Corrective"));
            Assert.That(taskJson.GetProperty("targetScope").GetString(), Is.EqualTo("Plant"));
            Assert.That(taskJson.GetProperty("status").GetString(), Is.EqualTo("Scheduled"));
            Assert.That(taskJson.GetProperty("executionDate").GetString(), Is.EqualTo(today.AddDays(2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        });

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
    }

    [Test]
    public async Task ChangeStatus_WhenOpenTaskAndConfirmed_Returns200AndKeepsTask()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedPlantAsync(owner.UserId);
        var taskId = await SeedOpenCorrectiveTaskAsync(seeded);

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", VietnamToday().AddDays(-1), confirmOpenTasks: true);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        var task = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
        Assert.Multiple(() =>
        {
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Scheduled));
        });
    }

    [Test]
    public async Task ChangeStatus_WhenEffectiveDateBeforePlantingDate_Returns400()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedPlantAsync(owner.UserId);
        var invalidDate = seeded.PlantingDate.AddDays(-1);

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", invalidDate);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.StatusEffectiveDateBeforePlantingDate"));
    }

    [Test]
    public async Task ChangeStatus_WhenEffectiveDateInFuture_Returns400()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedPlantAsync(owner.UserId);
        var futureDate = VietnamToday().AddDays(2);

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", futureDate);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.StatusEffectiveDateInFuture"));
    }

    [Test]
    public async Task ChangeStatus_WhenReasonMissing_Returns400ReasonRequired()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedPlantAsync(owner.UserId);

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", VietnamToday().AddDays(-1), reason: null);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));
        var validationErrors = root.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString())
            .ToList();
        Assert.That(validationErrors, Does.Contain("Plant.Reason.Required"));
    }

    [Test]
    public async Task ChangeStatus_WhenNewStatusEnded_Returns400InvalidValue()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await SeedPlantAsync(owner.UserId);

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Ended", VietnamToday().AddDays(-1));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        var validationErrors = root.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString())
            .ToList();
        Assert.That(validationErrors, Does.Contain("Plant.NewStatus.InvalidValue"));
    }
}
