using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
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
    private static readonly Regex _versionFormat = new("^[0-9A-F]{64}$");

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
        string? confirmedOpenTasksVersion = null,
        string? rowVersion = null)
    {
        var body = new Dictionary<string, object?>
        {
            ["plantingDate"] = plantingDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["reason"] = reason
        };

        if (currentPlantId.HasValue)
        {
            body["currentPlantId"] = currentPlantId.Value;
            string? resolvedRowVersion = rowVersion;
            if (resolvedRowVersion is null)
            {
                using var scope = _factory.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var plant = await db.Plants.AsNoTracking().FirstOrDefaultAsync(p => p.Id == currentPlantId.Value);
                if (plant is not null)
                {
                    resolvedRowVersion = Convert.ToBase64String(plant.RowVersion);
                }
            }
            body["rowVersion"] = resolvedRowVersion;
        }

        if (varietyId.HasValue)
        {
            body["varietyId"] = varietyId.Value;
        }

        if (confirmedOpenTasksVersion is not null)
        {
            body["confirmedOpenTasksVersion"] = confirmedOpenTasksVersion;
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

    private static async Task<(int OpenTaskCount, string? OpenTasksVersion)> ReadOpenTasksSummaryAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        return (root.GetProperty("openTaskCount").GetInt32(), root.GetProperty("openTasksVersion").GetString());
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
    public async Task Replace_WhenReasonKeyOmittedAndOldPlantAlreadyEnded_Returns201()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, plantAlreadyEnded: true);
        var today = PlantSpatialSeeder.VietnamToday();
        var plantingDate = today.AddDays(-1);

        var body = new Dictionary<string, object?>
        {
            ["currentPlantId"] = null,
            ["varietyId"] = seeded.VarietyId,
            ["plantingDate"] = plantingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/plants/positions/{seeded.PositionId}/replacements")
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", owner.Token);

        // Act
        var response = await _client.SendAsync(request);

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
            Assert.That(oldPlant.StatusReason, Is.EqualTo("Removed earlier."));
        });

        var newPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == newPlantId);
        Assert.Multiple(() =>
        {
            Assert.That(newPlant.ReplacesPlantId, Is.EqualTo(seeded.PlantId));
            Assert.That(newPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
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
        Assert.That(root.GetProperty("openTaskCount").GetInt32(), Is.EqualTo(1));
        Assert.That(root.GetProperty("openTasksVersion").GetString(), Does.Match(_versionFormat));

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
        var date = today.AddDays(-1);

        // Act
        var firstResponse = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, seeded.VarietyId, date);
        Assert.That(firstResponse.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var (_, version) = await ReadOpenTasksSummaryAsync(firstResponse);

        var response = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, seeded.VarietyId, date, confirmedOpenTasksVersion: version);

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var oldPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
        var task = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Scheduled));
    }

    [Test]
    public async Task Replace_WhenMoreThan500OpenTasks_ConfirmsWithVersionAndReturns201()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var taskIds = await PlantSpatialSeeder.SeedOpenCorrectiveTasksAsync(_factory.Services, seeded, 501);
        var date = PlantSpatialSeeder.VietnamToday().AddDays(-1);

        // Act
        var firstResponse = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, seeded.VarietyId, date);

        // Assert 1: unconfirmed returns 409 with full count, page-1 tasks, and version
        Assert.That(firstResponse.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        using (var doc = JsonDocument.Parse(await firstResponse.Content.ReadAsStringAsync()))
        {
            var root = doc.RootElement;
            Assert.That(root.GetProperty("errorCode").GetString(), Is.EqualTo("Plant.OpenTasksNotConfirmed"));
            Assert.That(root.GetProperty("openTaskCount").GetInt32(), Is.EqualTo(501));
            Assert.That(root.GetProperty("openTasks").GetArrayLength(), Is.EqualTo(100));
            var firstPageIds = root.GetProperty("openTasks").EnumerateArray().Select(t => t.GetProperty("id").GetGuid()).ToList();
            Assert.That(firstPageIds, Is.EqualTo(taskIds.Take(100).ToList()));
            Assert.That(root.GetProperty("openTasksVersion").GetString(), Does.Match(_versionFormat));
        }

        var (_, version) = await ReadOpenTasksSummaryAsync(firstResponse);

        // Act 2: confirmed with version returns 201
        var response = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, seeded.VarietyId, date, confirmedOpenTasksVersion: version);

        // Assert 2
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var oldPlant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        var totalPlants = await db.Plants.CountAsync(p => p.PlantPositionId == seeded.PositionId);
        var scheduledTasksCount = await db.CareTasks.CountAsync(t => t.TargetPlantId == seeded.PlantId && t.Status == CareTaskStatus.Scheduled);
        Assert.Multiple(() =>
        {
            Assert.That(oldPlant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
            Assert.That(totalPlants, Is.EqualTo(2));
            Assert.That(scheduledTasksCount, Is.EqualTo(501));
        });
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

    [Test]
    public async Task Replace_WhenCurrentPlantIdWithStaleRowVersion_Returns409Conflict()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();
        const string staleRowVersion = "CQgHBgUEAwI=";

        var response = await PostReplaceAsync(
            seeded.PositionId, owner.Token, seeded.PlantId, seeded.VarietyId, today.AddDays(-1), _reason,
            rowVersion: staleRowVersion);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var content = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(content);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
    }
}
