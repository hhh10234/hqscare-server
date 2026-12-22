using System.Text.RegularExpressions;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public class PlantOpenTasksSnapshotIntegrationTests
{
    private static readonly Regex _versionFormat = new("^[0-9A-F]{64}$");

    private CustomWebApplicationFactory _factory = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _factory = new CustomWebApplicationFactory();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _factory.Dispose();
    }

    private async Task<Guid> CreateOwnerIdAsync()
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        return await TestAuthHelpers.SeedUserAsync(_factory, $"user_{unique}", $"user_{unique}@test.com", "StrongPassword123!");
    }

    private async Task<PlantOpenTasksSnapshotResponse> GetSnapshotAsync(Guid plantId)
    {
        using var scope = _factory.Services.CreateScope();
        var plantQueries = scope.ServiceProvider.GetRequiredService<IPlantQueries>();
        return await plantQueries.GetOpenTasksSnapshotAsync(plantId);
    }

    [Test]
    public async Task GetOpenTasksSnapshot_WhenNoOpenTasks_ReturnsZeroCountNullVersionAndNoTasks()
    {
        // Arrange
        var ownerId = await CreateOwnerIdAsync();
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);

        // Act
        var snapshot = await GetSnapshotAsync(seeded.PlantId);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(snapshot.OpenTaskCount, Is.EqualTo(0));
            Assert.That(snapshot.Version, Is.Null);
            Assert.That(snapshot.Tasks, Is.Empty);
        });
    }

    [Test]
    public async Task GetOpenTasksSnapshot_WhenTwoOpenTasks_ReturnsCountVersionAndTasksInExecutionDateOrder()
    {
        // Arrange
        var ownerId = await CreateOwnerIdAsync();
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        var taskIds = await PlantSpatialSeeder.SeedOpenCorrectiveTasksAsync(_factory.Services, seeded, 2);

        // Act
        var snapshot = await GetSnapshotAsync(seeded.PlantId);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(snapshot.OpenTaskCount, Is.EqualTo(2));
            Assert.That(snapshot.Version, Does.Match(_versionFormat));
            Assert.That(snapshot.Tasks.Select(t => t.Id).ToList(), Is.EqualTo(taskIds));
        });
    }

    [Test]
    public async Task GetOpenTasksSnapshot_WhenNothingChanged_ReturnsSameVersion()
    {
        // Arrange
        var ownerId = await CreateOwnerIdAsync();
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        await PlantSpatialSeeder.SeedOpenCorrectiveTasksAsync(_factory.Services, seeded, 2);

        // Act
        var first = await GetSnapshotAsync(seeded.PlantId);
        var second = await GetSnapshotAsync(seeded.PlantId);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(first.Version, Does.Match(_versionFormat));
            Assert.That(second.Version, Is.EqualTo(first.Version));
        });
    }

    [Test]
    public async Task GetOpenTasksSnapshot_WhenTaskAdded_ReturnsDifferentVersion()
    {
        // Arrange
        var ownerId = await CreateOwnerIdAsync();
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        await PlantSpatialSeeder.SeedOpenCorrectiveTasksAsync(_factory.Services, seeded, 1);
        var first = await GetSnapshotAsync(seeded.PlantId);

        // Act
        await PlantSpatialSeeder.SeedOpenCorrectiveTasksAsync(_factory.Services, seeded, 1);
        var second = await GetSnapshotAsync(seeded.PlantId);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(first.OpenTaskCount, Is.EqualTo(1));
            Assert.That(second.OpenTaskCount, Is.EqualTo(2));
            Assert.That(first.Version, Does.Match(_versionFormat));
            Assert.That(second.Version, Does.Match(_versionFormat));
            Assert.That(second.Version, Is.Not.EqualTo(first.Version));
        });
    }

    [Test]
    public async Task GetOpenTasksSnapshot_WhenOnlyAnotherPlantGetsTask_KeepsVersion()
    {
        // Arrange
        var ownerA = await CreateOwnerIdAsync();
        var plantA = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerA);
        await PlantSpatialSeeder.SeedOpenCorrectiveTasksAsync(_factory.Services, plantA, 1);
        var versionA1 = (await GetSnapshotAsync(plantA.PlantId)).Version;

        // Act
        var ownerB = await CreateOwnerIdAsync();
        var plantB = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerB);
        await PlantSpatialSeeder.SeedOpenCorrectiveTasksAsync(_factory.Services, plantB, 1);

        var versionA2 = (await GetSnapshotAsync(plantA.PlantId)).Version;

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(versionA1, Does.Match(_versionFormat));
            Assert.That(versionA2, Is.EqualTo(versionA1));
        });
    }

    [Test]
    public async Task GetOpenTasksSnapshot_WhenMoreThan500OpenTasks_ReturnsTotalCountFirstHundredAndVersion()
    {
        // Arrange
        var ownerId = await CreateOwnerIdAsync();
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        var taskIds = await PlantSpatialSeeder.SeedOpenCorrectiveTasksAsync(_factory.Services, seeded, 501);

        // Act
        var snapshot = await GetSnapshotAsync(seeded.PlantId);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(snapshot.OpenTaskCount, Is.EqualTo(501));
            Assert.That(snapshot.Tasks, Has.Count.EqualTo(100));
            Assert.That(snapshot.Tasks.Select(t => t.Id).ToList(), Is.EqualTo(taskIds.Take(100).ToList()));
            Assert.That(snapshot.Version, Does.Match(_versionFormat));
        });
    }

    [Test]
    public async Task GetOpenTasksSnapshot_WhenTaskTargetsPlantThroughSpecificPlants_IncludesIt()
    {
        // Arrange
        var ownerId = await CreateOwnerIdAsync();
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);

        Guid taskId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var today = PlantSpatialSeeder.VietnamToday();

            var plant = await db.Plants
                .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
                .SingleAsync(p => p.Id == seeded.PlantId);

            var zoneId = plant.PlantPosition!.PlantingRow!.ZoneId;
            var zone = await db.Zones.SingleAsync(z => z.Id == zoneId);

            var finding = Finding.Create(seeded.OrchardId, today, InspectionScope.Plant, "Leaf spots observed.",
                affectedPlantId: plant.Id, affectedPlant: plant).Value;
            db.Findings.Add(finding);

            var taskResult = CareTask.CreateCorrective(
                seeded.OrchardId,
                finding.Id,
                "Spray fungicide.",
                CareTaskTargetScope.SpecificPlants,
                today.AddDays(1),
                finding: finding,
                targetZoneId: zone.Id,
                targetZone: zone,
                specificPlants: [plant]);

            Assert.That(taskResult.IsSuccess, Is.True, () => $"Failed to create CareTask: {taskResult.Error.Code} - {taskResult.Error.Description}");
            var task = taskResult.Value;
            db.CareTasks.Add(task);
            await db.SaveChangesAsync();
            taskId = task.Id;
        }

        // Act
        var snapshot = await GetSnapshotAsync(seeded.PlantId);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(snapshot.OpenTaskCount, Is.EqualTo(1));
            Assert.That(snapshot.Tasks, Has.Count.EqualTo(1));
            Assert.That(snapshot.Tasks[0].Id, Is.EqualTo(taskId));
        });
    }
}
