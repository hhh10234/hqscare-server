using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.DTOs;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public class PlantOpenTasksQueryIntegrationTests
{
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

    private async Task<IReadOnlyList<Guid>> SeedOpenTasksAsync(SeededPlant seeded, int count)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = PlantSpatialSeeder.VietnamToday();

        var plant = await db.Plants
            .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
            .SingleAsync(p => p.Id == seeded.PlantId);

        var finding = Finding.Create(seeded.OrchardId, today, InspectionScope.Plant, "Leaf spots observed.",
            affectedPlantId: plant.Id, affectedPlant: plant).Value;
        db.Findings.Add(finding);

        var taskIds = new List<Guid>(count);
        for (var i = 0; i < count; i++)
        {
            var task = CareTask.CreateCorrective(seeded.OrchardId, finding.Id, "Spray fungicide.",
                CareTaskTargetScope.Plant, today.AddDays(1 + i), finding: finding,
                targetPlantId: plant.Id, targetPlant: plant).Value;
            db.CareTasks.Add(task);
            taskIds.Add(task.Id);
        }

        await db.SaveChangesAsync();
        return taskIds;
    }

    private async Task<IReadOnlyList<PlantOpenTaskDto>> GetUnconfirmedOpenTasksAsync(
        Guid plantId,
        IReadOnlyList<Guid> confirmedTaskIds)
    {
        using var scope = _factory.Services.CreateScope();
        var plantQueries = scope.ServiceProvider.GetRequiredService<IPlantQueries>();
        return await plantQueries.GetUnconfirmedOpenTasksTargetingPlantAsync(plantId, confirmedTaskIds);
    }

    [Test]
    public async Task GetUnconfirmedOpenTasks_WhenNoneConfirmed_ReturnsAllOpenTasks()
    {
        // Arrange
        var ownerId = await CreateOwnerIdAsync();
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        var taskIds = await SeedOpenTasksAsync(seeded, 2);

        // Act
        var result = await GetUnconfirmedOpenTasksAsync(seeded.PlantId, []);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Has.Count.EqualTo(2));
            Assert.That(result.Select(t => t.Id).ToList(), Is.EqualTo(taskIds));
        });
    }

    [Test]
    public async Task GetUnconfirmedOpenTasks_WhenSomeConfirmed_ReturnsOnlyUnconfirmed()
    {
        // Arrange
        var ownerId = await CreateOwnerIdAsync();
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        var taskIds = await SeedOpenTasksAsync(seeded, 2);
        var confirmed = new[] { taskIds[0] };

        // Act
        var result = await GetUnconfirmedOpenTasksAsync(seeded.PlantId, confirmed);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Has.Count.EqualTo(1));
            Assert.That(result[0].Id, Is.EqualTo(taskIds[1]));
        });
    }

    [Test]
    public async Task GetUnconfirmedOpenTasks_WhenAllConfirmed_ReturnsEmpty()
    {
        // Arrange
        var ownerId = await CreateOwnerIdAsync();
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        var taskIds = await SeedOpenTasksAsync(seeded, 2);
        var confirmed = taskIds;

        // Act
        var result = await GetUnconfirmedOpenTasksAsync(seeded.PlantId, confirmed);

        // Assert
        Assert.That(result, Is.Empty);
    }

    [Test]
    public async Task GetUnconfirmedOpenTasks_WhenConfirmedListHasUnknownIds_IgnoresThem()
    {
        // Arrange
        var ownerId = await CreateOwnerIdAsync();
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        var taskIds = await SeedOpenTasksAsync(seeded, 2);
        var confirmed = new[] { Guid.NewGuid() };

        // Act
        var result = await GetUnconfirmedOpenTasksAsync(seeded.PlantId, confirmed);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Has.Count.EqualTo(2));
            Assert.That(result.Select(t => t.Id).ToList(), Is.EqualTo(taskIds));
        });
    }

    [Test]
    public async Task GetUnconfirmedOpenTasks_WhenMoreThanLimitAndFirstHundredConfirmed_ReturnsRemaining()
    {
        // Arrange
        var ownerId = await CreateOwnerIdAsync();
        var seeded = await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId);
        var taskIds = await SeedOpenTasksAsync(seeded, 101);
        var confirmed = taskIds.Take(100).ToList();

        // Act
        var result = await GetUnconfirmedOpenTasksAsync(seeded.PlantId, confirmed);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result, Has.Count.EqualTo(1));
            Assert.That(result[0].Id, Is.EqualTo(taskIds[100]));
        });
    }
}
