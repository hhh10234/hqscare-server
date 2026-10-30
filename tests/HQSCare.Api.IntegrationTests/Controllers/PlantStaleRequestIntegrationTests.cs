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
public class PlantStaleRequestIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;
    private HttpClient _client = null!;
    private const string _reason = "Replaced due to age and low productivity.";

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

    private async Task<HttpResponseMessage> PostChangeStatusAsync(
        Guid plantId,
        string? token,
        string? newStatus,
        DateOnly? effectiveDate,
        string? reason,
        IReadOnlyList<Guid>? confirmedOpenTaskIds = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/plants/{plantId}/status-changes")
        {
            Content = JsonContent.Create(new
            {
                newStatus,
                effectiveDate = effectiveDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                reason,
                confirmedOpenTaskIds
            })
        };

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        return await _client.SendAsync(request);
    }

    private static async Task<string?> ReadErrorCodeAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("errorCode", out var code) ? code.GetString() : null;
    }

    private static async Task<IReadOnlyList<Guid>> ReadOpenTaskIdsAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        if (!doc.RootElement.TryGetProperty("openTasks", out var openTasks))
        {
            return [];
        }

        return openTasks.EnumerateArray()
            .Select(t => t.GetProperty("id").GetGuid())
            .ToList();
    }

    [Test]
    public async Task Replace_WhenOtherTabAlreadyReplacedPlant_Returns409AndChangesNothing()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var taskId = await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);
        var today = PlantSpatialSeeder.VietnamToday();
        var date = today.AddDays(-1);
        const string reasonA = "Replaced from tab A.";
        const string reasonB = "Replaced from tab B.";

        // Tab A: replace without confirming open task -> 409 OpenTasksNotConfirmed
        var responseA1 = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, seeded.VarietyId, date, reasonA);
        Assert.That(responseA1.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await ReadErrorCodeAsync(responseA1), Is.EqualTo("Plant.OpenTasksNotConfirmed"));
        Assert.That(await ReadOpenTaskIdsAsync(responseA1), Is.EqualTo([taskId]));

        // Tab B: replace with confirmed task -> 201 Created (new plant Y)
        var responseB = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, seeded.VarietyId, date, reasonB, confirmedOpenTaskIds: [taskId]);
        Assert.That(responseB.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        using var docB = JsonDocument.Parse(await responseB.Content.ReadAsStringAsync());
        var newPlantId = docB.RootElement.GetProperty("id").GetGuid();

        // Tab A sends again with confirmed task -> 409 CurrentPlantChanged
        var responseA2 = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, seeded.VarietyId, date, reasonA, confirmedOpenTaskIds: [taskId]);
        Assert.That(responseA2.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await ReadErrorCodeAsync(responseA2), Is.EqualTo("Plant.CurrentPlantChanged"));

        // DB asserts: exactly 2 plants, Y is Active, X is Removed with reasonB, exactly 2 change histories, task is Scheduled
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plants = await db.Plants.AsNoTracking().Where(p => p.PlantPositionId == seeded.PositionId).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(plants, Has.Count.EqualTo(2));
            var plantX = plants.Single(p => p.Id == seeded.PlantId);
            var plantY = plants.Single(p => p.Id == newPlantId);
            Assert.That(plantY.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(plantX.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
            Assert.That(plantX.StatusReason, Is.EqualTo(reasonB));
        });

        var histories = await db.ChangeHistories.AsNoTracking()
            .Where(h => h.EntityId == seeded.PlantId || h.EntityId == newPlantId)
            .ToListAsync();
        Assert.That(histories, Has.Count.EqualTo(2));

        var task = await db.CareTasks.AsNoTracking().SingleAsync(t => t.Id == taskId);
        Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Scheduled));
    }

    [Test]
    public async Task Replace_WhenOtherTabEndedPlantViaStatusChange_Returns409AndKeepsOtherTabsReason()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var today = PlantSpatialSeeder.VietnamToday();
        var date = today.AddDays(-1);
        const string reasonA = "Replaced from tab A.";
        const string reasonB = "Tree died, reported from tab B.";

        // Tab B: status change X to Dead -> 200 OK
        var responseB = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", date, reasonB);
        Assert.That(responseB.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        // Tab A: replace X -> 409 CurrentPlantChanged
        var responseA = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, seeded.VarietyId, date, reasonA);
        Assert.That(responseA.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await ReadErrorCodeAsync(responseA), Is.EqualTo("Plant.CurrentPlantChanged"));

        // DB asserts: exactly 1 plant (X), Dead, reason is reasonB
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plants = await db.Plants.AsNoTracking().Where(p => p.PlantPositionId == seeded.PositionId).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(plants, Has.Count.EqualTo(1));
            Assert.That(plants[0].Id, Is.EqualTo(seeded.PlantId));
            Assert.That(plants[0].LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
            Assert.That(plants[0].StatusReason, Is.EqualTo(reasonB));
        });
    }

    [Test]
    public async Task Replace_WhenPositionLookedEmptyButOtherTabPlanted_Returns409()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId, plantAlreadyEnded: true);
        var today = PlantSpatialSeeder.VietnamToday();
        var date = today.AddDays(-1);

        // Tab B: replaces on ended plant position (currentPlantId = null) -> 201 Created (new plant Y)
        var responseB = await PostReplaceAsync(seeded.PositionId, owner.Token, currentPlantId: null, seeded.VarietyId, date, reason: null);
        Assert.That(responseB.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        // Tab A: attempts to replace on same empty position (currentPlantId = null) -> 409 CurrentPlantChanged
        var responseA = await PostReplaceAsync(seeded.PositionId, owner.Token, currentPlantId: null, seeded.VarietyId, date, reason: null);
        Assert.That(responseA.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await ReadErrorCodeAsync(responseA), Is.EqualTo("Plant.CurrentPlantChanged"));

        // DB asserts: exactly 2 plants at position, exactly 1 Active
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var plants = await db.Plants.AsNoTracking().Where(p => p.PlantPositionId == seeded.PositionId).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(plants, Has.Count.EqualTo(2));
            Assert.That(plants.Count(p => p.LifecycleStatus == PlantLifecycleStatus.Active), Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Replace_WhenTaskCreatedAfterWarning_Returns409WithOnlyNewTask()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var task1Id = await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);
        var today = PlantSpatialSeeder.VietnamToday();
        var date = today.AddDays(-1);

        // Tab A: replace without confirming -> 409 with [T1]
        var responseA1 = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, seeded.VarietyId, date, _reason);
        Assert.That(responseA1.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await ReadOpenTaskIdsAsync(responseA1), Is.EqualTo([task1Id]));

        // New task T2 created in background
        var task2Id = await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);

        // Tab A: sends [T1] -> 409 OpenTasksNotConfirmed with only [T2]
        var responseA2 = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, seeded.VarietyId, date, _reason, confirmedOpenTaskIds: [task1Id]);
        Assert.That(responseA2.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await ReadErrorCodeAsync(responseA2), Is.EqualTo("Plant.OpenTasksNotConfirmed"));
        Assert.That(await ReadOpenTaskIdsAsync(responseA2), Is.EqualTo([task2Id]));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plants = await db.Plants.AsNoTracking().Where(p => p.PlantPositionId == seeded.PositionId).ToListAsync();
            Assert.Multiple(() =>
            {
                Assert.That(plants, Has.Count.EqualTo(1));
                Assert.That(plants[0].LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            });
        }

        // Tab A: sends [T1, T2] -> 201 Created
        var responseA3 = await PostReplaceAsync(seeded.PositionId, owner.Token, seeded.PlantId, seeded.VarietyId, date, _reason, confirmedOpenTaskIds: [task1Id, task2Id]);
        Assert.That(responseA3.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    [Test]
    public async Task ChangeStatus_WhenTaskCreatedAfterWarning_Returns409WithOnlyNewTask()
    {
        // Arrange
        var owner = await _client.CreateAndLoginUserAsync(_factory);
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, owner.UserId);
        var task1Id = await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);
        var today = PlantSpatialSeeder.VietnamToday();
        var date = today.AddDays(-1);
        const string reason = "Tree died after storm.";

        // Tab A: status change without confirming -> 409 with [T1]
        var responseA1 = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", date, reason);
        Assert.That(responseA1.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await ReadOpenTaskIdsAsync(responseA1), Is.EqualTo([task1Id]));

        // New task T2 created in background
        var task2Id = await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);

        // Tab A: status change confirming [T1] -> 409 OpenTasksNotConfirmed with only [T2]
        var responseA2 = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", date, reason, confirmedOpenTaskIds: [task1Id]);
        Assert.That(responseA2.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That(await ReadErrorCodeAsync(responseA2), Is.EqualTo("Plant.OpenTasksNotConfirmed"));
        Assert.That(await ReadOpenTaskIdsAsync(responseA2), Is.EqualTo([task2Id]));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
        }

        // Tab A: status change confirming [T1, T2] -> 200 OK, plant is Dead
        var responseA3 = await PostChangeStatusAsync(seeded.PlantId, owner.Token, "Dead", date, reason, confirmedOpenTaskIds: [task1Id, task2Id]);
        Assert.That(responseA3.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var plant = await db.Plants.AsNoTracking().SingleAsync(p => p.Id == seeded.PlantId);
            Assert.That(plant.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Dead));
        }
    }
}
