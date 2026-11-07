using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Controllers;

[TestFixture]
public class ChangePlantStatusIntegrationTests
{
    private static readonly Regex _versionFormat = new("^[0-9A-F]{64}$");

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

    private async Task<HttpResponseMessage> PostChangeStatusAsync(
        Guid plantId,
        string? token,
        string? newStatus,
        DateOnly? effectiveDate,
        string? reason = "Tree died after flooding.",
        string? confirmedOpenTasksVersion = null,
        string? rowVersion = null)
    {
        string? resolvedRowVersion = rowVersion;
        if (resolvedRowVersion is null)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant = await db.Plants.AsNoTracking().FirstOrDefaultAsync(p => p.Id == plantId);
            if (plant is not null)
            {
                resolvedRowVersion = Convert.ToBase64String(plant.RowVersion);
            }
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/plants/{plantId}/status-changes")
        {
            Content = JsonContent.Create(new
            {
                newStatus,
                effectiveDate = effectiveDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                reason,
                confirmedOpenTasksVersion,
                rowVersion = resolvedRowVersion
            })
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
    public async Task ChangeStatus_WhenOwnerMarksPlantDead_Returns200AndPersistsStatusAndHistory()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();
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
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();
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
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerA.UserId);

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, ownerB.Token, "Dead", PlantSpatialSeeder.VietnamToday().AddDays(-1));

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
        var dummyRowVersion = Convert.ToBase64String(new byte[8] { 1, 2, 3, 4, 5, 6, 7, 8 });

        // Act
        var response = await PostChangeStatusAsync(
            nonExistentId,
            owner.Token,
            "Dead",
            PlantSpatialSeeder.VietnamToday().AddDays(-1),
            rowVersion: dummyRowVersion);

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
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var adminToken = await _client.GetAdminTokenAsync(_factory);

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, adminToken, "Dead", PlantSpatialSeeder.VietnamToday().AddDays(-1));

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
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, token: null, "Dead", PlantSpatialSeeder.VietnamToday().AddDays(-1));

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
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, plantAlreadyEnded: true);

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", PlantSpatialSeeder.VietnamToday().AddDays(-1));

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
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, orchardInactive: true);

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", PlantSpatialSeeder.VietnamToday().AddDays(-1));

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
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var taskId = await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);
        var today = PlantSpatialSeeder.VietnamToday();

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", today.AddDays(-1));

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
            Assert.That(root.GetProperty("openTaskCount").GetInt32(), Is.EqualTo(1));
            Assert.That(root.GetProperty("openTasksVersion").GetString(), Does.Match(_versionFormat));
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
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var taskId = await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);
        var date = PlantSpatialSeeder.VietnamToday().AddDays(-1);

        // Act
        var firstResponse = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", date);
        Assert.That(firstResponse.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var (_, version) = await ReadOpenTasksSummaryAsync(firstResponse);

        var response = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", date, confirmedOpenTasksVersion: version);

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
    public async Task ChangeStatus_WhenMoreThan500OpenTasks_ConfirmsWithVersionAndReturns200()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var taskIds = await PlantSpatialSeeder.SeedOpenCorrectiveTasksAsync(_factory.Services, seeded, 501);
        var date = PlantSpatialSeeder.VietnamToday().AddDays(-1);

        // Act
        var firstResponse = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", date);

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

        // Act 2: confirmed with version returns 200
        var response = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", date, confirmedOpenTasksVersion: version);

        // Assert 2
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
        var scheduledTasksCount = await db.CareTasks.CountAsync(t => t.TargetPlantId == seeded.PlantId && t.Status == CareTaskStatus.Scheduled);
        Assert.Multiple(() =>
        {
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(scheduledTasksCount, Is.EqualTo(501));
        });
    }

    [Test]
    public async Task ChangeStatus_WhenEffectiveDateBeforePlantingDate_Returns400()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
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
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var futureDate = PlantSpatialSeeder.VietnamToday().AddDays(2);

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
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", PlantSpatialSeeder.VietnamToday().AddDays(-1), reason: null);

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
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);

        // Act
        var response = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Ended", PlantSpatialSeeder.VietnamToday().AddDays(-1));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        var validationErrors = root.GetProperty("validationErrors").EnumerateArray()
            .Select(e => e.GetProperty("code").GetString())
            .ToList();
        Assert.That(validationErrors, Does.Contain("Plant.NewStatus.InvalidValue"));
    }

    [Test]
    public async Task ChangeStatus_WhenStaleRowVersion_Returns409Conflict()
    {
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();
        const string staleRowVersion = "AQIDBAUGBwg=";

        var response = await PostChangeStatusAsync(
            seeded.PlantId, owner.Token, "Dead", today.AddDays(-1), "Tree died after flooding.",
            rowVersion: staleRowVersion);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        var content = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(content);
        Assert.That(doc.RootElement.GetProperty("errorCode").GetString(), Is.EqualTo("Common.ConcurrencyConflict"));
    }
}
