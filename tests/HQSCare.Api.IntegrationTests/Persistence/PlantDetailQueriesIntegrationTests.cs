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
public class PlantDetailQueriesIntegrationTests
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

    private async Task<Guid> SeedOwnerAsync()
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        return await TestAuthHelpers.SeedUserAsync(
            _factory, $"detail_owner_{unique}", $"detail_owner_{unique}@hqscare.com", "StrongPassword123!");
    }

    private async Task<SeededPlant> SeedPlantAsync(bool orchardInactive = false, bool plantAlreadyEnded = false)
    {
        var ownerId = await SeedOwnerAsync();
        return await PlantSpatialSeeder.SeedPlantAsync(_factory.Services, ownerId, orchardInactive, plantAlreadyEnded);
    }

    private async Task<Guid> GetOwnerIdAsync(Guid orchardId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.MemberOrchards.Where(o => o.Id == orchardId).Select(o => o.OwnerId!.Value).SingleAsync();
    }

    private async Task<PlantDetailDto?> GetDetailAsync(Guid ownerId, Guid plantId)
    {
        using var scope = _factory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<IPlantQueries>();
        return await queries.GetDetailAsync(ownerId, plantId);
    }

    private async Task<PlantPositionHistoryDto?> GetPositionHistoryAsync(Guid ownerId, Guid positionId)
    {
        using var scope = _factory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<IPlantQueries>();
        return await queries.GetPositionHistoryAsync(ownerId, positionId);
    }

    private async Task<Guid> ReplaceAsync(Guid oldPlantId, Guid varietyId)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var today = PlantSpatialSeeder.VietnamToday();

        var oldPlant = await db.Plants.SingleAsync(p => p.Id == oldPlantId);
        var result = oldPlant.IsTerminal
            ? Plant.ReplacePlant(oldPlant, varietyId, today, today)
            : Plant.ReplacePlant(oldPlant, varietyId, today, today, PlantLifecycleStatus.Removed, "Replaced by a new tree.");
        Assert.That(result.IsSuccess, Is.True, "Seed replacement must be valid.");

        var newPlant = result.Value.newPlant;
        db.Plants.Add(newPlant);
        await db.SaveChangesAsync();
        return newPlant.Id;
    }

    [Test]
    public async Task GetDetailAsync_WhenPlantOwnedByCaller_ReturnsCurrentInfoAndLocation()
    {
        var seeded = await SeedPlantAsync();
        var ownerId = await GetOwnerIdAsync(seeded.OrchardId);

        var detail = await GetDetailAsync(ownerId, seeded.PlantId);

        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.Id, Is.EqualTo(seeded.PlantId));
            Assert.That(detail.RowVersion, Has.Length.EqualTo(8));
            Assert.That(detail.Location.PositionId, Is.EqualTo(seeded.PositionId));
            Assert.That(detail.Location.PositionCode, Is.EqualTo(1));
            Assert.That(detail.Location.RowCode, Is.EqualTo("ROW-01"));
            Assert.That(detail.Location.RowName, Is.EqualTo("Row 1"));
            Assert.That(detail.Location.ZoneCode, Is.EqualTo("ZN-01"));
            Assert.That(detail.Location.ZoneName, Is.EqualTo("Zone 1"));
            Assert.That(detail.Location.Location.Type, Is.EqualTo("Point"));
            Assert.That(detail.Location.Location.Coordinates[0], Is.EqualTo(106.15).Within(1e-9), "GeoJSON x must be longitude.");
            Assert.That(detail.Location.Location.Coordinates[1], Is.EqualTo(10.15).Within(1e-9), "GeoJSON y must be latitude.");
            Assert.That(detail.VarietyId, Is.EqualTo(seeded.VarietyId));
            Assert.That(detail.VarietyCode, Does.StartWith("VR"));
            Assert.That(detail.VarietyName, Is.EqualTo("Cam Sanh"));
            Assert.That(detail.PlantingDate, Is.EqualTo(seeded.PlantingDate));
            Assert.That(detail.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Active));
            Assert.That(detail.IsEnded, Is.False);
            Assert.That(detail.StatusReason, Is.Null);
            Assert.That(detail.ReplacesPlantId, Is.Null);
            Assert.That(detail.StatusHistory, Has.Count.EqualTo(1));
            Assert.That(detail.PositionHistory.Select(p => p.PlantId), Is.EqualTo(new[] { seeded.PlantId }));
            Assert.That(detail.PositionHistoryCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetDetailAsync_WhenPlantBelongsToAnotherOwner_ReturnsNull()
    {
        var seeded = await SeedPlantAsync();
        var otherOwnerId = await SeedOwnerAsync();

        var detail = await GetDetailAsync(otherOwnerId, seeded.PlantId);

        Assert.That(detail, Is.Null);
    }

    [Test]
    public async Task GetDetailAsync_WhenPlantDoesNotExist_ReturnsNull()
    {
        var ownerId = await SeedOwnerAsync();

        var detail = await GetDetailAsync(ownerId, Guid.NewGuid());

        Assert.That(detail, Is.Null);
    }

    [Test]
    public async Task GetDetailAsync_WhenOrchardInactive_ReturnsDetail()
    {
        var seeded = await SeedPlantAsync(orchardInactive: true);
        var ownerId = await GetOwnerIdAsync(seeded.OrchardId);

        var detail = await GetDetailAsync(ownerId, seeded.PlantId);

        Assert.That(detail?.Id, Is.EqualTo(seeded.PlantId));
    }

    [Test]
    public async Task GetDetailAsync_WhenPlantEnded_ReturnsEndStatusAndTwoStatusHistoryItems()
    {
        var seeded = await SeedPlantAsync(plantAlreadyEnded: true);
        var ownerId = await GetOwnerIdAsync(seeded.OrchardId);
        var endDate = PlantSpatialSeeder.VietnamToday().AddDays(-5);

        var detail = await GetDetailAsync(ownerId, seeded.PlantId);

        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
            Assert.That(detail.IsEnded, Is.True);
            Assert.That(detail.StatusEffectiveDate, Is.EqualTo(endDate));
            Assert.That(detail.StatusReason, Is.EqualTo("Removed earlier."));
            Assert.That(detail.StatusHistory.Select(s => s.Status),
                Is.EqualTo(new[] { PlantLifecycleStatus.Removed, PlantLifecycleStatus.Active }));
            Assert.That(detail.StatusHistory[0].EffectiveDate, Is.EqualTo(endDate));
            Assert.That(detail.StatusHistory[1].EffectiveDate, Is.EqualTo(seeded.PlantingDate));
        });
    }

    [Test]
    public async Task GetDetailAsync_ReturnsPositionHistoryInReplacementOrder()
    {
        var seeded = await SeedPlantAsync();
        var ownerId = await GetOwnerIdAsync(seeded.OrchardId);
        var secondId = await ReplaceAsync(seeded.PlantId, seeded.VarietyId);
        var thirdId = await ReplaceAsync(secondId, seeded.VarietyId);

        var current = await GetDetailAsync(ownerId, thirdId);
        var first = await GetDetailAsync(ownerId, seeded.PlantId);

        Assert.That(current, Is.Not.Null);
        Assert.That(first, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(current!.ReplacesPlantId, Is.EqualTo(secondId));
            Assert.That(current.PositionHistory.Select(p => p.PlantId), Is.EqualTo(new[] { thirdId, secondId, seeded.PlantId }));
            Assert.That(current.PositionHistory.Select(p => p.ReplacesPlantId), Is.EqualTo(new Guid?[] { secondId, seeded.PlantId, null }));
            Assert.That(current.PositionHistory.Select(p => p.LifecycleStatus),
                Is.EqualTo(new[] { PlantLifecycleStatus.Active, PlantLifecycleStatus.Removed, PlantLifecycleStatus.Removed }));
            Assert.That(current.PositionHistoryCount, Is.EqualTo(3));
            Assert.That(first!.PositionHistory.Select(p => p.PlantId), Is.EqualTo(new[] { thirdId, secondId, seeded.PlantId }),
                "An ended plant shows the whole history of its position.");
        });
    }

    [Test]
    public async Task GetDetailAsync_ReturnsCareTasksTargetingPlantDirectlyOrAsSpecificPlant()
    {
        var seeded = await SeedPlantAsync();
        var ownerId = await GetOwnerIdAsync(seeded.OrchardId);
        var today = PlantSpatialSeeder.VietnamToday();
        var taskIds = await PlantSpatialSeeder.SeedRoutineCareTasksAsync(_factory.Services, seeded,
            (CareTaskTargetScope.Plant, today.AddDays(1)),
            (CareTaskTargetScope.SpecificPlants, today.AddDays(2)),
            (CareTaskTargetScope.Row, today.AddDays(3)));

        var detail = await GetDetailAsync(ownerId, seeded.PlantId);

        Assert.That(detail, Is.Not.Null);
        var history = detail!.LinkedHistory;
        Assert.Multiple(() =>
        {
            Assert.That(history.CareTasks.Select(t => t.Id), Is.EqualTo(new[] { taskIds[1], taskIds[0] }),
                "Row-level tasks are not the plant's own history.");
            Assert.That(history.CareTasks.Select(t => t.TargetScope),
                Is.EqualTo(new[] { CareTaskTargetScope.SpecificPlants, CareTaskTargetScope.Plant }));
            Assert.That(history.CareTasks.Select(t => t.TaskType), Is.All.EqualTo(CareTaskType.RoutineCare));
            Assert.That(history.CareTasks.Select(t => t.Status), Is.All.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(history.CareTaskCount, Is.EqualTo(2));
            Assert.That(history.CorrectiveTasks, Is.Empty);
            Assert.That(history.CorrectiveTaskCount, Is.Zero);
        });
    }

    [Test]
    public async Task GetDetailAsync_ReturnsCorrectiveTasksSeparatelyWithFindingId()
    {
        var seeded = await SeedPlantAsync();
        var ownerId = await GetOwnerIdAsync(seeded.OrchardId);
        var taskId = await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);

        var detail = await GetDetailAsync(ownerId, seeded.PlantId);

        Assert.That(detail, Is.Not.Null);
        var history = detail!.LinkedHistory;
        Assert.That(history.CorrectiveTasks, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(history.CorrectiveTasks[0].Id, Is.EqualTo(taskId));
            Assert.That(history.CorrectiveTasks[0].TaskType, Is.EqualTo(CareTaskType.Corrective));
            Assert.That(history.CorrectiveTasks[0].FindingId, Is.EqualTo(history.Findings.Single().Id));
            Assert.That(history.CorrectiveTaskCount, Is.EqualTo(1));
            Assert.That(history.CareTasks, Is.Empty);
            Assert.That(history.CareTaskCount, Is.Zero);
        });
    }

    [Test]
    public async Task GetDetailAsync_ReturnsInspectionsAndFindingsOfThePlantOnly()
    {
        var seeded = await SeedPlantAsync();
        var ownerId = await GetOwnerIdAsync(seeded.OrchardId);
        var other = await SeedPlantAsync();
        var today = PlantSpatialSeeder.VietnamToday();

        var inspectionId = await PlantSpatialSeeder.SeedInspectionAsync(_factory.Services, seeded, today.AddDays(-2));
        await PlantSpatialSeeder.SeedInspectionAsync(_factory.Services, seeded, today.AddDays(-1), InspectionScope.Row);
        var findingId = await PlantSpatialSeeder.SeedFindingAsync(_factory.Services, seeded, today.AddDays(-3));
        await PlantSpatialSeeder.SeedFindingAsync(_factory.Services, seeded, today.AddDays(-1), InspectionScope.Row);
        await PlantSpatialSeeder.SeedInspectionAsync(_factory.Services, other, today.AddDays(-1));
        await PlantSpatialSeeder.SeedFindingAsync(_factory.Services, other, today.AddDays(-1));

        var detail = await GetDetailAsync(ownerId, seeded.PlantId);

        Assert.That(detail, Is.Not.Null);
        var history = detail!.LinkedHistory;
        Assert.That(history.Inspections, Has.Count.EqualTo(1));
        Assert.That(history.Findings, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(history.Inspections[0].Id, Is.EqualTo(inspectionId));
            Assert.That(history.Inspections[0].InspectionDate, Is.EqualTo(today.AddDays(-2)));
            Assert.That(history.Inspections[0].Result, Is.EqualTo(InspectionOutcome.AbnormalityFound));
            Assert.That(history.Inspections[0].Notes, Is.EqualTo("Leaves yellowing."));
            Assert.That(history.InspectionCount, Is.EqualTo(1));
            Assert.That(history.Findings[0].Id, Is.EqualTo(findingId));
            Assert.That(history.Findings[0].RecordedDate, Is.EqualTo(today.AddDays(-3)));
            Assert.That(history.Findings[0].Status, Is.EqualTo(FindingStatus.OpenMonitoring));
            Assert.That(history.Findings[0].Description, Is.EqualTo("Leaf spots observed."));
            Assert.That(history.FindingCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetDetailAsync_DoesNotReturnLinkedHistoryOfPreviousPlantAtSamePosition()
    {
        var seeded = await SeedPlantAsync();
        var ownerId = await GetOwnerIdAsync(seeded.OrchardId);
        await PlantSpatialSeeder.SeedOpenCorrectiveTaskAsync(_factory.Services, seeded);
        await PlantSpatialSeeder.SeedInspectionAsync(_factory.Services, seeded, PlantSpatialSeeder.VietnamToday());
        var newPlantId = await ReplaceAsync(seeded.PlantId, seeded.VarietyId);

        var newPlant = await GetDetailAsync(ownerId, newPlantId);
        var oldPlant = await GetDetailAsync(ownerId, seeded.PlantId);

        Assert.That(newPlant, Is.Not.Null);
        Assert.That(oldPlant, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(newPlant!.LinkedHistory.CorrectiveTaskCount, Is.Zero);
            Assert.That(newPlant.LinkedHistory.InspectionCount, Is.Zero);
            Assert.That(newPlant.LinkedHistory.FindingCount, Is.Zero);
            Assert.That(oldPlant!.LinkedHistory.CorrectiveTaskCount, Is.EqualTo(1), "The ended plant keeps its own history.");
            Assert.That(oldPlant.LinkedHistory.InspectionCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetDetailAsync_WhenNoLinkedHistory_ReturnsEmptyListsZeroCountsAndHarvestUnavailable()
    {
        var seeded = await SeedPlantAsync();
        var ownerId = await GetOwnerIdAsync(seeded.OrchardId);

        var detail = await GetDetailAsync(ownerId, seeded.PlantId);

        Assert.That(detail, Is.Not.Null);
        var history = detail!.LinkedHistory;
        Assert.Multiple(() =>
        {
            Assert.That(history.CareTasks, Is.Empty);
            Assert.That(history.CorrectiveTasks, Is.Empty);
            Assert.That(history.Inspections, Is.Empty);
            Assert.That(history.Findings, Is.Empty);
            Assert.That(history.CareTaskCount + history.CorrectiveTaskCount + history.InspectionCount + history.FindingCount, Is.Zero);
            Assert.That(history.HarvestHistoryAvailable, Is.False);
        });
    }

    [Test]
    public async Task GetDetailAsync_WhenCorrectiveTasksExceedLimit_ReturnsNewest50AndTotalCount()
    {
        var seeded = await SeedPlantAsync();
        var ownerId = await GetOwnerIdAsync(seeded.OrchardId);
        var taskIds = await PlantSpatialSeeder.SeedOpenCorrectiveTasksAsync(_factory.Services, seeded, 51);

        var detail = await GetDetailAsync(ownerId, seeded.PlantId);

        Assert.That(detail, Is.Not.Null);
        var history = detail!.LinkedHistory;
        Assert.Multiple(() =>
        {
            Assert.That(history.CorrectiveTasks, Has.Count.EqualTo(50));
            Assert.That(history.CorrectiveTaskCount, Is.EqualTo(51));
            Assert.That(history.CorrectiveTasks[0].Id, Is.EqualTo(taskIds[50]), "The task with the latest execution date comes first.");
            Assert.That(history.CorrectiveTasks.Select(t => t.Id), Does.Not.Contain(taskIds[0]), "The oldest task is cut.");
        });
    }

    [Test]
    public async Task GetDetailAsync_OrdersLinkedHistoryNewestFirstWithIdTieBreak()
    {
        var seeded = await SeedPlantAsync();
        var ownerId = await GetOwnerIdAsync(seeded.OrchardId);
        var today = PlantSpatialSeeder.VietnamToday();
        await PlantSpatialSeeder.SeedRoutineCareTasksAsync(_factory.Services, seeded,
            (CareTaskTargetScope.Plant, today.AddDays(1)),
            (CareTaskTargetScope.Plant, today.AddDays(5)),
            (CareTaskTargetScope.Plant, today.AddDays(5)),
            (CareTaskTargetScope.Plant, today.AddDays(3)));

        var firstRead = await GetDetailAsync(ownerId, seeded.PlantId);
        var secondRead = await GetDetailAsync(ownerId, seeded.PlantId);

        Assert.That(firstRead, Is.Not.Null);
        Assert.That(secondRead, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(firstRead!.LinkedHistory.CareTasks.Select(t => t.ExecutionDate),
                Is.EqualTo(new[] { today.AddDays(5), today.AddDays(5), today.AddDays(3), today.AddDays(1) }));
            Assert.That(secondRead!.LinkedHistory.CareTasks.Select(t => t.Id),
                Is.EqualTo(firstRead.LinkedHistory.CareTasks.Select(t => t.Id)), "Tasks on the same date keep a stable order.");
        });
    }

    [Test]
    public async Task GetPositionHistoryAsync_WhenPositionOwnedByCaller_ReturnsLocationAndEndedPlants()
    {
        var seeded = await SeedPlantAsync(plantAlreadyEnded: true);
        var ownerId = await GetOwnerIdAsync(seeded.OrchardId);

        var history = await GetPositionHistoryAsync(ownerId, seeded.PositionId);

        Assert.That(history, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(history!.Location.PositionId, Is.EqualTo(seeded.PositionId));
            Assert.That(history.Location.RowCode, Is.EqualTo("ROW-01"));
            Assert.That(history.Location.ZoneCode, Is.EqualTo("ZN-01"));
            Assert.That(history.Plants.Select(p => p.PlantId), Is.EqualTo(new[] { seeded.PlantId }));
            Assert.That(history.Plants[0].LifecycleStatus, Is.EqualTo(PlantLifecycleStatus.Removed));
            Assert.That(history.Plants[0].StatusReason, Is.EqualTo("Removed earlier."));
            Assert.That(history.Plants[0].VarietyName, Is.EqualTo("Cam Sanh"));
            Assert.That(history.PlantCount, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task GetPositionHistoryAsync_WhenPositionBelongsToAnotherOwner_ReturnsNull()
    {
        var seeded = await SeedPlantAsync();
        var otherOwnerId = await SeedOwnerAsync();

        var history = await GetPositionHistoryAsync(otherOwnerId, seeded.PositionId);

        Assert.That(history, Is.Null);
    }

    [Test]
    public async Task GetPositionHistoryAsync_WhenPositionNeverHadPlant_ReturnsEmptyList()
    {
        var ownerId = await SeedOwnerAsync();
        var seeded = await PlantSpatialSeeder.SeedPositionWithoutPlantAsync(_factory.Services, ownerId);

        var history = await GetPositionHistoryAsync(ownerId, seeded.PositionId);

        Assert.That(history, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(history!.Location.PositionId, Is.EqualTo(seeded.PositionId));
            Assert.That(history.Plants, Is.Empty);
            Assert.That(history.PlantCount, Is.Zero);
        });
    }
}
