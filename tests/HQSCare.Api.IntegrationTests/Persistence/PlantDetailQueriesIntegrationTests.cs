using System.Data.Common;
using System.Data.SqlTypes;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.Plants;
using HQSCare.Application.Features.Plants.Contracts;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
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

    private async Task<PlantDetailResponse?> GetDetailAsync(Guid ownerId, Guid plantId)
    {
        using var scope = _factory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<IPlantQueries>();
        return await queries.GetDetailAsync(ownerId, plantId);
    }

    private async Task<PlantPositionHistoryResponse?> GetPositionHistoryAsync(Guid ownerId, Guid positionId)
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
            Assert.That(detail.Location.RowId, Is.Not.EqualTo(Guid.Empty));
            Assert.That(detail.Location.RowName, Is.EqualTo("Row 1"));
            Assert.That(detail.Location.ZoneId, Is.Not.EqualTo(Guid.Empty));
            Assert.That(detail.Location.ZoneName, Is.EqualTo("Zone 1"));
            Assert.That(detail.Location.Location.Type, Is.EqualTo("Point"));
            Assert.That(detail.Location.Location.Coordinates[0], Is.EqualTo(106.15).Within(1e-9), "GeoJSON x must be longitude.");
            Assert.That(detail.Location.Location.Coordinates[1], Is.EqualTo(10.15).Within(1e-9), "GeoJSON y must be latitude.");
            Assert.That(detail.VarietyId, Is.EqualTo(seeded.VarietyId));
            Assert.That(detail.PositionHistory[0].VarietyId, Is.EqualTo(seeded.VarietyId));
            Assert.That(detail.PositionHistory[0].VarietyName, Is.EqualTo("Cam Sanh"));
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
    public async Task GetDetailAsync_ReturnsEveryStoredTaskStatusButExcludesRowAndZoneTasks()
    {
        var seeded = await SeedPlantAsync();
        var ownerId = await GetOwnerIdAsync(seeded.OrchardId);
        var today = PlantSpatialSeeder.VietnamToday();
        CareTaskStatus[] statuses =
        [
            CareTaskStatus.Scheduled, CareTaskStatus.InProgress, CareTaskStatus.Completed,
            CareTaskStatus.Verified, CareTaskStatus.Cancelled
        ];
        var routineInputs = statuses.Select((_, index) =>
            (index % 2 == 0 ? CareTaskTargetScope.Plant : CareTaskTargetScope.SpecificPlants, today.AddDays(index + 1)))
            .Concat([(CareTaskTargetScope.Row, today.AddDays(10)), (CareTaskTargetScope.Zone, today.AddDays(11))])
            .ToArray();
        var routineIds = await PlantSpatialSeeder.SeedRoutineCareTasksAsync(_factory.Services, seeded, routineInputs);
        var correctiveIds = await PlantSpatialSeeder.SeedOpenCorrectiveTasksAsync(_factory.Services, seeded, statuses.Length);
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var ids = routineIds.Concat(correctiveIds).ToArray();
            var tasks = await db.CareTasks.Where(t => ids.Contains(t.Id)).ToDictionaryAsync(t => t.Id);
            // Seed stored read-model states, not the task workflow being exercised by other modules.
            for (var index = 0; index < statuses.Length; index++)
            {
                db.Entry(tasks[routineIds[index]]).Property(t => t.Status).CurrentValue = statuses[index];
                db.Entry(tasks[correctiveIds[index]]).Property(t => t.Status).CurrentValue = statuses[index];
            }

            // Retain the existing junction while adding the direct target to exercise OR deduplication.
            var overlappingTask = tasks[routineIds[1]];
            db.Entry(overlappingTask).Property(t => t.TargetScope).CurrentValue = CareTaskTargetScope.Plant;
            db.Entry(overlappingTask).Property(t => t.TargetZoneId).CurrentValue = null;
            db.Entry(overlappingTask).Property(t => t.TargetPlantId).CurrentValue = seeded.PlantId;
            await db.SaveChangesAsync();
        }

        var detail = await GetDetailAsync(ownerId, seeded.PlantId);

        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.LinkedHistory.CareTasks.Select(t => t.Id), Is.EqualTo(routineIds.Take(5).Reverse()));
            Assert.That(detail.LinkedHistory.CareTasks.Select(t => t.Status), Is.EqualTo(statuses.Reverse()));
            Assert.That(detail.LinkedHistory.CareTaskCount, Is.EqualTo(5));
            Assert.That(detail.LinkedHistory.CorrectiveTasks.Select(t => t.Id), Is.EqualTo(correctiveIds.Reverse()));
            Assert.That(detail.LinkedHistory.CorrectiveTasks.Select(t => t.Status), Is.EqualTo(statuses.Reverse()));
            Assert.That(detail.LinkedHistory.CorrectiveTaskCount, Is.EqualTo(5));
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

    [TestCase(0)]
    [TestCase(50)]
    [TestCase(51)]
    public async Task GetDetailAsync_LinkedHistoryBoundaries_ReturnsExactNewestItemsAndFullCounts(int count)
    {
        var seeded = await SeedPlantAsync();
        var ownerId = await GetOwnerIdAsync(seeded.OrchardId);
        var today = PlantSpatialSeeder.VietnamToday();
        var routineDates = Enumerable.Range(0, count)
            .Select(i => (CareTaskTargetScope.Plant, today.AddDays(i + 1)))
            .ToArray();
        var routineIds = await PlantSpatialSeeder.SeedRoutineCareTasksAsync(_factory.Services, seeded, routineDates);
        var inspectionIds = new List<Guid>();
        var findingIds = new List<Guid>();
        for (var i = 0; i < count; i++)
        {
            var date = today.AddDays(-count + i);
            inspectionIds.Add(await PlantSpatialSeeder.SeedInspectionAsync(_factory.Services, seeded, date));
            findingIds.Add(await PlantSpatialSeeder.SeedFindingAsync(_factory.Services, seeded, date));
        }

        var detail = await GetDetailAsync(ownerId, seeded.PlantId);

        Assert.That(detail, Is.Not.Null);
        var history = detail!.LinkedHistory;
        Assert.Multiple(() =>
        {
            Assert.That(history.CareTasks.Select(t => t.Id), Is.EqualTo(routineIds.Reverse().Take(50)));
            Assert.That(history.CareTaskCount, Is.EqualTo(count));
            Assert.That(history.Inspections.Select(i => i.Id), Is.EqualTo(inspectionIds.AsEnumerable().Reverse().Take(50)));
            Assert.That(history.InspectionCount, Is.EqualTo(count));
            Assert.That(history.FindingCount, Is.EqualTo(count));
            Assert.That(history.Findings.Select(f => f.Id), Is.EqualTo(findingIds.AsEnumerable().Reverse().Take(50)));
        });
    }

    [TestCase(0)]
    [TestCase(50)]
    [TestCase(51)]
    public async Task GetPositionHistoryAsync_Boundaries_ReturnsExactReplacementOrderAndFullCount(int count)
    {
        var ownerId = await SeedOwnerAsync();
        var seeded = await PlantSpatialSeeder.SeedPositionWithoutPlantAsync(_factory.Services, ownerId);
        var expectedIds = new List<Guid>();
        if (count > 0)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var result = Plant.Create(seeded.PositionId, seeded.VarietyId, PlantSpatialSeeder.VietnamToday(), PlantSpatialSeeder.VietnamToday());
            Assert.That(result.IsSuccess, Is.True);
            db.Plants.Add(result.Value);
            await db.SaveChangesAsync();
            expectedIds.Add(result.Value.Id);
        }

        for (var i = 1; i < count; i++)
        {
            expectedIds.Add(await ReplaceAsync(expectedIds[^1], seeded.VarietyId));
        }

        var history = await GetPositionHistoryAsync(ownerId, seeded.PositionId);

        Assert.That(history, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(history!.PlantCount, Is.EqualTo(count));
            Assert.That(history.Plants.Select(p => p.PlantId), Is.EqualTo(expectedIds.AsEnumerable().Reverse().Take(50)));
        });
    }

    [TestCase(0)]
    [TestCase(50)]
    [TestCase(51)]
    public async Task GetDetailAsync_CorrectiveTaskBoundaries_ReturnsExactNewestItemsAndFullCount(int count)
    {
        var seeded = await SeedPlantAsync();
        var ownerId = await GetOwnerIdAsync(seeded.OrchardId);
        var taskIds = await PlantSpatialSeeder.SeedOpenCorrectiveTasksAsync(_factory.Services, seeded, count);

        var detail = await GetDetailAsync(ownerId, seeded.PlantId);

        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.LinkedHistory.CorrectiveTasks.Select(t => t.Id), Is.EqualTo(taskIds.Reverse().Take(50)));
            Assert.That(detail.LinkedHistory.CorrectiveTaskCount, Is.EqualTo(count));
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
        var routineIds = await PlantSpatialSeeder.SeedRoutineCareTasksAsync(_factory.Services, seeded,
            (CareTaskTargetScope.Plant, today.AddDays(1)),
            (CareTaskTargetScope.Plant, today.AddDays(5)),
            (CareTaskTargetScope.Plant, today.AddDays(5)),
            (CareTaskTargetScope.Plant, today.AddDays(3)));
        var correctiveIds = await PlantSpatialSeeder.SeedOpenCorrectiveTasksAsync(_factory.Services, seeded, 3, sameExecutionDate: true);
        var inspectionIds = new List<Guid>();
        var findingIds = new List<Guid>();
        for (var index = 0; index < 3; index++)
        {
            inspectionIds.Add(await PlantSpatialSeeder.SeedInspectionAsync(_factory.Services, seeded, today.AddDays(-1)));
            findingIds.Add(await PlantSpatialSeeder.SeedFindingAsync(_factory.Services, seeded, today.AddDays(-1)));
        }

        // SqlGuid uses SQL Server uniqueidentifier ordering rather than Guid.CompareTo.
        var expectedRoutineIds = new[] { routineIds[1], routineIds[2] }
            .OrderByDescending(id => new SqlGuid(id))
            .Concat([routineIds[3], routineIds[0]])
            .ToArray();
        Guid correctiveFindingId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            correctiveFindingId = await db.Findings.Where(f => f.AffectedPlantId == seeded.PlantId && f.RecordedDate == today)
                .Select(f => f.Id).SingleAsync();
        }

        var detail = await GetDetailAsync(ownerId, seeded.PlantId);

        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.LinkedHistory.CareTasks.Select(t => t.ExecutionDate),
                Is.EqualTo(new[] { today.AddDays(5), today.AddDays(5), today.AddDays(3), today.AddDays(1) }));
            Assert.That(detail.LinkedHistory.CareTasks.Select(t => t.Id), Is.EqualTo(expectedRoutineIds));
            Assert.That(detail.LinkedHistory.CorrectiveTasks.Select(t => t.Id),
                Is.EqualTo(correctiveIds.OrderByDescending(id => new SqlGuid(id))));
            Assert.That(detail.LinkedHistory.Inspections.Select(t => t.Id),
                Is.EqualTo(inspectionIds.OrderByDescending(id => new SqlGuid(id))));
            Assert.That(detail.LinkedHistory.Findings.Select(t => t.Id),
                Is.EqualTo(new[] { correctiveFindingId }.Concat(findingIds.OrderByDescending(id => new SqlGuid(id)))));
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
            Assert.That(history.Location.RowName, Is.EqualTo("Row 1"));
            Assert.That(history.Location.ZoneName, Is.EqualTo("Zone 1"));
            Assert.That(history.Plants[0].VarietyId, Is.EqualTo(seeded.VarietyId));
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

    [Test]
    public async Task GetDetailAsync_SqlShapeAndQueryCount_VerifiesExact12QueriesAndBoundsAndNoSelectStar()
    {
        var seeded = await SeedPlantAsync();
        var ownerId = await GetOwnerIdAsync(seeded.OrchardId);

        var observer = new SqlQueryObserver();
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(observer);
            }));

        using var scope = factory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<IPlantQueries>();
        observer.Reset();
        var detail = await queries.GetDetailAsync(ownerId, seeded.PlantId);

        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            // Exact 12 terminal queries per HOW 179 and SPEC §16.5 / R3 (1 root plant + 1 location + 2 position history + 8 linked history)
            Assert.That(observer.Commands, Has.Count.EqualTo(12));

            // Owner filter in root plant query
            Assert.That(observer.Commands[0], Does.Contain("OwnerId"), "Root query must enforce owner predicate.");

            // Explicit column projections - no SELECT *
            foreach (var cmd in observer.Commands)
            {
                Assert.That(cmd, Does.Not.Contain("SELECT *"), "Queries must project explicit columns, never SELECT *.");
            }

            // Top bounds and scalar counts on list queries
            var listQueriesWithTop = observer.Commands.Where(cmd => cmd.Contains("TOP(")).ToList();
            Assert.That(listQueriesWithTop.Count, Is.GreaterThanOrEqualTo(6), "List queries must push TOP() before materialization.");
            Assert.That(observer.TopBounds, Is.Not.Empty);
            Assert.That(observer.TopBounds, Is.All.EqualTo(50), "All TOP bounds in plant detail queries must be parameterized to 50.");

            var scalarCountQueries = observer.Commands.Where(cmd => cmd.Contains("COUNT(")).ToList();
            Assert.That(scalarCountQueries, Has.Count.EqualTo(5), "Position and 4 linked history categories must execute scalar COUNT.");
        });
    }

    [Test]
    public async Task GetPositionHistoryAsync_SqlShapeAndQueryCount_VerifiesExact3QueriesAndBoundsAndNoSelectStar()
    {
        var seeded = await SeedPlantAsync();
        var ownerId = await GetOwnerIdAsync(seeded.OrchardId);

        var observer = new SqlQueryObserver();
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IHostedService>();
                services.AddSingleton<Microsoft.EntityFrameworkCore.Diagnostics.IInterceptor>(observer);
            }));

        using var scope = factory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<IPlantQueries>();
        observer.Reset();
        var history = await queries.GetPositionHistoryAsync(ownerId, seeded.PositionId);

        Assert.That(history, Is.Not.Null);
        Assert.Multiple(() =>
        {
            // Exact 3 terminal queries: 1 location + 1 position plants (Take 50) + 1 scalar count
            Assert.That(observer.Commands, Has.Count.EqualTo(3));

            // Owner filter in location query
            Assert.That(observer.Commands[0], Does.Contain("OwnerId"), "Location query must enforce owner predicate.");

            // Explicit column projections - no SELECT *
            foreach (var cmd in observer.Commands)
            {
                Assert.That(cmd, Does.Not.Contain("SELECT *"), "Queries must project explicit columns, never SELECT *.");
            }

            // Take 50 pushed to SQL
            Assert.That(observer.Commands[1], Does.Contain("TOP("), "Plant list query must push TOP() to SQL.");
            Assert.That(observer.TopBounds, Has.Count.EqualTo(1));
            Assert.That(observer.TopBounds[0], Is.EqualTo(50), "Plant position history must parameterize TOP to 50.");

            // Scalar count pushed to SQL
            Assert.That(observer.Commands[2], Does.Contain("COUNT("), "Count query must execute scalar COUNT.");
        });
    }

    private sealed class SqlQueryObserver : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];
        public List<int> TopBounds { get; } = [];

        public void Reset()
        {
            Commands.Clear();
            TopBounds.Clear();
        }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            if (!command.CommandText.Contains("PasswordResetDeliveries") &&
                !command.CommandText.Contains("__EFMigrationsHistory") &&
                !command.CommandText.Contains("sp_getapplock") &&
                !command.CommandText.Contains("CooperativeRepresentative"))
            {
                Commands.Add(command.CommandText);

                // Safe extraction of numeric TOP bound without capturing raw parameter values or credentials
                var match = System.Text.RegularExpressions.Regex.Match(
                    command.CommandText,
                    @"TOP\s*\((@\w+)\)",
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase);

                if (match.Success)
                {
                    var paramPlaceholder = match.Groups[1].Value;
                    foreach (System.Data.Common.DbParameter p in command.Parameters)
                    {
                        if (string.Equals(p.ParameterName, paramPlaceholder, StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(p.ParameterName, paramPlaceholder.TrimStart('@'), StringComparison.OrdinalIgnoreCase))
                        {
                            if (p.Value is int intVal)
                            {
                                TopBounds.Add(intVal);
                            }
                            else if (int.TryParse(p.Value?.ToString(), out var parsedInt))
                            {
                                TopBounds.Add(parsedInt);
                            }
                            break;
                        }
                    }
                }
            }
            return base.ReaderExecutedAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<object?> ScalarExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            object? result,
            CancellationToken cancellationToken = default)
        {
            if (!command.CommandText.Contains("PasswordResetDeliveries") &&
                !command.CommandText.Contains("__EFMigrationsHistory") &&
                !command.CommandText.Contains("sp_getapplock") &&
                !command.CommandText.Contains("CooperativeRepresentative"))
            {
                Commands.Add(command.CommandText);
            }
            return base.ScalarExecutedAsync(command, eventData, result, cancellationToken);
        }
    }
}
