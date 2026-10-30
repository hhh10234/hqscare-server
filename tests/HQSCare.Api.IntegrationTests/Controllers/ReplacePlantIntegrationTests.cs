using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class ReplacePlantIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;

    private const string _reason = "Old tree removed after storm damage.";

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

    private async Task<HttpResponseMessage> PostReplaceAsync(
        Guid positionId,
        string? token,
        Guid? currentPlantId,
        Guid? varietyId,
        DateOnly? plantingDate,
        string? reason = _reason,
        IReadOnlyList<Guid>? confirmedOpenTaskIds = null)
    {
        var body = new Dictionary<string, object?>
        {
            ["plantingDate"] = plantingDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["reason"] = reason
        };

        if (currentPlantId.HasValue)
        {
            body["currentPlantId"] = currentPlantId.Value;
        }

        if (varietyId.HasValue)
        {
            body["varietyId"] = varietyId.Value;
        }

        if (confirmedOpenTaskIds is not null)
        {
            body["confirmedOpenTaskIds"] = confirmedOpenTaskIds;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/plants/positions/{positionId}/replacements")
        {
            Content = JsonContent.Create(body)
        };

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await _client.SendAsync(request);
    }

    [Test]
    public async Task Replace_WhenActivePlant_Returns201EndsOldPlantAndLinksNewPlant()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();
        var plantingDate = today.AddDays(-1);

        // Act
        var response = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, seeded.VarietyId, plantingDate, _reason);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var newPlantId = doc.RootElement.GetProperty("id").GetGuid();
        Assert.That(newPlantId, Is.Not.EqualTo(Guid.Empty));
        Assert.That(newPlantId, Is.Not.EqualTo(seeded.PlantId));

        Assert.That(response.Headers.Location, Is.Not.Null);
        Assert.That(response.Headers.Location!.ToString(), Does.EndWith($"/api/plants/{newPlantId}"));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var oldPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        Assert.Multiple(() =>
        {
            Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
            Assert.That(oldPlant.StatusEffectiveDate, Is.EqualTo(plantingDate));
            Assert.That(oldPlant.StatusReason, Is.EqualTo(_reason));
        });

        var newPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == newPlantId);
        Assert.Multiple(() =>
        {
            Assert.That(newPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(newPlant.PlantPositionId, Is.EqualTo(seeded.PositionId));
            Assert.That(newPlant.ReplacesPlantId, Is.EqualTo(seeded.PlantId));
            Assert.That(newPlant.PlantingDate, Is.EqualTo(plantingDate));
        });

        var oldHistories = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == seeded.PlantId && h.EntityType == "Plant")
            .ToListAsync();
        Assert.That(oldHistories, Has.Count.EqualTo(1));
        var oldHist = oldHistories[0];
        Assert.Multiple(() =>
        {
            Assert.That(oldHist.Action, Is.EqualTo("StatusChange"));
            Assert.That(oldHist.ChangedBy, Is.EqualTo(owner.UserId));
            Assert.That(oldHist.ActorType, Is.EqualTo(ActorType.User));
        });

        var newHistories = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == newPlantId && h.EntityType == "Plant")
            .ToListAsync();
        Assert.That(newHistories, Has.Count.EqualTo(1));
        var newHist = newHistories[0];
        Assert.Multiple(() =>
        {
            Assert.That(newHist.Action, Is.EqualTo("Create"));
            Assert.That(newHist.Reason, Is.EqualTo(_reason));
            Assert.That(newHist.ChangedBy, Is.EqualTo(owner.UserId));
            Assert.That(newHist.ActorType, Is.EqualTo(ActorType.User));
        });
    }

    [Test]
    public async Task Replace_WhenOldPlantAlreadyEnded_Returns201AndKeepsOldPlantUnchanged()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, plantAlreadyEnded: true);
        var today = PlantSpatialSeeder.VietnamToday();
        var plantingDate = today.AddDays(-1);

        // Act
        var response = await PostReplaceAsync(seeded.PositionId, owner.Token, null, seeded.VarietyId, plantingDate, reason: null);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var newPlantId = doc.RootElement.GetProperty("id").GetGuid();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var oldPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        Assert.Multiple(() =>
        {
            Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
            Assert.That(oldPlant.StatusEffectiveDate, Is.EqualTo(today.AddDays(-5)));
            Assert.That(oldPlant.StatusReason, Is.EqualTo("Removed earlier."));
        });

        var newPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == newPlantId);
        Assert.Multiple(() =>
        {
            Assert.That(newPlant.ReplacesPlantId, Is.EqualTo(seeded.PlantId));
            Assert.That(newPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
        });

        var oldHistories = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == seeded.PlantId && h.EntityType == "Plant")
            .ToListAsync();
        Assert.That(oldHistories, Has.Count.EqualTo(0));

        var newHistories = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == newPlantId && h.EntityType == "Plant")
            .ToListAsync();
        Assert.That(newHistories, Has.Count.EqualTo(1));
        var newHist = newHistories[0];
        Assert.Multiple(() =>
        {
            Assert.That(newHist.Action, Is.EqualTo("Create"));
            Assert.That(newHist.Reason, Is.Null);
            Assert.That(newHist.ChangedBy, Is.EqualTo(owner.UserId));
            Assert.That(newHist.ActorType, Is.EqualTo(ActorType.User));
        });
    }

    [Test]
    public async Task Replace_WhenPositionHasNoPlant_Returns409NoPlantToReplace()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPositionWithoutPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();

        // Act
        var response = await PostReplaceAsync(seeded.PositionId, owner.Token, null, seeded.VarietyId, today.AddDays(-1));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.NoPlantToReplace"));
    }

    [Test]
    public async Task Replace_WhenPositionBelongsToAnotherOwner_Returns404()
    {
        // Arrange
        var ownerA = await _client.CreateAndLoginUserAsync(_factory);
        var ownerB = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerA.UserId);
        var today = PlantSpatialSeeder.VietnamToday();

        // Act
        var response = await PostReplaceAsync(seeded.PositionId, ownerB.Token, seeded.PlantId, seeded.VarietyId, today.AddDays(-1));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("PlantPosition.NotFound"));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var oldPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
        var count = await db.Plants.CountAsync(p => p.PlantPositionId == seeded.PositionId);
        Assert.That(count, Is.EqualTo(1));
    }

    [Test]
    public async Task Replace_WhenPositionDoesNotExist_Returns404()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var nonExistentPositionId = Guid.NewGuid();
        var today = PlantSpatialSeeder.VietnamToday();

        // Act
        var response = await PostReplaceAsync(nonExistentPositionId, owner.Token, null, Guid.NewGuid(), today.AddDays(-1));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("PlantPosition.NotFound"));
    }

    [Test]
    public async Task Replace_WhenCallerIsCooperativeRepresentative_Returns403()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var adminToken = await _client.GetAdminTokenAsync(_factory);
        var today = PlantSpatialSeeder.VietnamToday();

        // Act
        var response = await PostReplaceAsync(seeded.PositionId, adminToken, seeded.PlantId, seeded.VarietyId, today.AddDays(-1));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Forbidden"));
    }

    [Test]
    public async Task Replace_WithoutToken_Returns401()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();

        // Act
        var response = await PostReplaceAsync(seeded.PositionId, token: null, seeded.PlantId, seeded.VarietyId, today.AddDays(-1));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Auth.Unauthorized"));
    }

    [Test]
    public async Task Replace_WhenOrchardInactive_Returns409OrchardInactive()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, orchardInactive: true);
        var today = PlantSpatialSeeder.VietnamToday();

        // Act
        var response = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, seeded.VarietyId, today.AddDays(-1));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("MemberOrchard.OrchardInactive"));
    }

    [Test]
    public async Task Replace_WhenVarietyDoesNotExist_Returns404VarietyNotFound()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();
        var nonExistentVarietyId = Guid.NewGuid();

        // Act
        var response = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, nonExistentVarietyId, today.AddDays(-1));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Variety.NotFound"));
    }

    [Test]
    public async Task Replace_WhenVarietyRetired_Returns409VarietyInactive()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var retiredVarietyId = await PlantSpatialSeeder.SeedVarietyAsync(_factory.Services, retired: true);
        var today = PlantSpatialSeeder.VietnamToday();

        // Act
        var response = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, retiredVarietyId, today.AddDays(-1));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Variety.Inactive"));
    }

    [Test]
    public async Task Replace_WhenOpenTaskAndNotConfirmed_Returns409WithOpenTasks()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var taskId = await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);
        var today = PlantSpatialSeeder.VietnamToday();

        // Act
        var response = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, seeded.VarietyId, today.AddDays(-1));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.OpenTasksNotConfirmed"));

        var openTasks = root.GetProperty("openTasks");
        Assert.That(openTasks.GetArrayLength(), Is.EqualTo(1));
        Assert.That(openTasks[0].GetProperty("id").GetGuid(), Is.EqualTo(taskId));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var oldPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
        var count = await db.Plants.CountAsync(p => p.PlantPositionId == seeded.PositionId);
        Assert.That(count, Is.EqualTo(1));
    }

    [Test]
    public async Task Replace_WhenOpenTaskAndConfirmed_Returns201()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var taskId = await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);
        var today = PlantSpatialSeeder.VietnamToday();

        // Act
        var response = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, seeded.VarietyId, today.AddDays(-1), confirmedOpenTaskIds: [taskId]);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var task = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Scheduled));
    }

    [Test]
    public async Task Replace_WhenReasonMissingForActivePlant_Returns400StatusReasonRequired()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();

        // Act
        var response = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, seeded.VarietyId, today.AddDays(-1), reason: null);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.StatusReasonRequired"));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var oldPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
    }

    [Test]
    public async Task Replace_WhenPlantingDateBeforeOldPlantEndDate_Returns400()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, plantAlreadyEnded: true);
        var today = PlantSpatialSeeder.VietnamToday();
        var plantingDate = today.AddDays(-10);

        // Act
        var response = await PostReplaceAsync(seeded.PositionId, owner.Token, null, seeded.VarietyId, plantingDate);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.ReplacementPlantingDateBeforeOldPlantEffectiveDate"));
    }

    [Test]
    public async Task Replace_WhenPlantingDateInFuture_Returns400PlantingDateInFuture()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();
        var futureDate = today.AddDays(2);

        // Act
        var response = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, seeded.VarietyId, futureDate);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.PlantingDateInFuture"));
    }

    [Test]
    public async Task Replace_WhenVarietyIdMissing_Returns400VarietyIdRequired()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();

        // Act: varietyId: null => key omitted from body
        var response = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, varietyId: null, today.AddDays(-1));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ValidationFailed"));

        var validationErrors = root.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString())
            .ToList();
        Assert.That(validationErrors, Does.Contain("Plant.VarietyId.Required"));
    }

    [Test]
    public async Task Replace_WhenCurrentPlantIdOmittedForActivePlant_Returns409CurrentPlantChanged()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();
        var plantingDate = today.AddDays(-1);

        // Act
        var response = await PostReplaceAsync(seeded.PositionId, owner.Token, currentPlantId: null, seeded.VarietyId, plantingDate, _reason);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.CurrentPlantChanged"));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plants = await db.Plants.AsNoTracking().Where(p => p.PlantPositionId == seeded.PositionId).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(plants, Has.Count.EqualTo(1));
            Assert.That(plants[0].Id, Is.EqualTo(seeded.PlantId));
            Assert.That(plants[0].LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
        });
    }
}
