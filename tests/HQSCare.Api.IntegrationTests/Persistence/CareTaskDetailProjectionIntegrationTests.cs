using System.Data.Common;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Features.CareTasks;
using HQSCare.Application.Features.CareTasks.Contracts;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Domain.ValueObjects;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

/// <summary>
/// Integration test suite for Package 4 persistence and projection operations.
/// Covers task-scoped attachment persistence (<see cref="IAttachmentRepository"/>)
/// and 2-step detail projection with in-memory stitching (<see cref="ICareTaskQueries.GetByIdAsync"/>).
/// Mapped to Report-5.2_Integration-Test cases IT-ATT-001..002 and IT-PRJ-001..007.
/// </summary>
[TestFixture]
public class CareTaskDetailProjectionIntegrationTests
{
    private sealed class CommandCounterInterceptor : DbCommandInterceptor
    {
        public List<string> ExecutedCommands { get; } = [];

        public int TotalCommands
        {
            get
            {
                lock (ExecutedCommands)
                {
                    return ExecutedCommands.Count;
                }
            }
        }

        public int AttachmentQueriesCount
        {
            get
            {
                lock (ExecutedCommands)
                {
                    return ExecutedCommands.Count(c =>
                        c.Contains("[Attachments]", StringComparison.OrdinalIgnoreCase) ||
                        c.Contains(" Attachments ", StringComparison.OrdinalIgnoreCase) ||
                        c.Contains(" Attachments\n", StringComparison.OrdinalIgnoreCase) ||
                        c.Contains(" Attachments\r", StringComparison.OrdinalIgnoreCase));
                }
            }
        }

        public void Reset()
        {
            lock (ExecutedCommands)
            {
                ExecutedCommands.Clear();
            }
        }

        private void Record(DbCommand command)
        {
            lock (ExecutedCommands)
            {
                ExecutedCommands.Add(command.CommandText);
            }
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            Record(command);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            Record(command);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override InterceptionResult<object> ScalarExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result)
        {
            Record(command);
            return base.ScalarExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            Record(command);
            return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result)
        {
            Record(command);
            return base.NonQueryExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            Record(command);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }

    private CustomWebApplicationFactory _factory = null!;
    private WebApplicationFactory<Program> _testFactory = null!;
    private HttpClient _client = null!;
    private CommandCounterInterceptor _interceptor = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _interceptor = new CommandCounterInterceptor();
        _factory = new CustomWebApplicationFactory();
        _testFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.AddSingleton<IInterceptor>(_interceptor);
            });
        });
        _client = _testFactory.CreateClient();
    }

    [SetUp]
    public void SetUp()
    {
        _interceptor.Reset();
    }

    [OneTimeTearDown]
    public async Task OneTimeTearDownAsync()
    {
        _client.Dispose();
        await _testFactory.DisposeAsync();
        await _factory.DisposeAsync();
    }

    #region Fixture Helpers

    private sealed record TestTaskEnvironment(
        Guid OrchardId,
        Guid ZoneId,
        Guid RowId,
        Guid PlantId,
        Guid VarietyId,
        Guid CropSeasonId,
        Guid CropSeasonStageId,
        CropSeason Season,
        CropSeasonStage Stage,
        Zone Zone,
        PlantingRow Row,
        Plant Plant);

    private async Task<TestTaskEnvironment> SeedEnvironmentAsync(Guid ownerId)
    {
        var seededPlant = await PlantSpatialSeeder.SeedPlantAsync(_testFactory.Services, ownerId);

        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var today = PlantSpatialSeeder.VietnamToday();

        var plant = await db.Plants
            .Include(p => p.PlantPosition!).ThenInclude(pp => pp.PlantingRow!).ThenInclude(r => r.Zone)
            .SingleAsync(p => p.Id == seededPlant.PlantId);
        var row = plant.PlantPosition!.PlantingRow!;
        var zone = row.Zone!;

        var lifecycle = VarietyLifecycle.Create(seededPlant.OrchardId, seededPlant.VarietyId, today, 1).Value;
        var lifecycleStage = lifecycle.AddLifecycleStage(10, "Productive").Value;
        var seasonalStage = lifecycleStage.AddSeasonalStage(10, "Flowering").Value;

        var season = CropSeason.Create(
            zone.Id,
            seededPlant.VarietyId,
            lifecycleStage.Id,
            lifecycle.Id,
            seasonalStage.Id,
            $"Season {suffix}",
            today,
            baselineLifecycle: lifecycle,
            zone: zone).Value;

        var planResult = season.ApplyCarePlan(lifecycle, today, new Dictionary<Guid, DateOnly>());
        Assert.That(planResult.IsSuccess, Is.True, $"ApplyCarePlan must succeed: {planResult.Error?.Code}");

        var stage = season.Stages.First(s => s.SeasonalStageId == seasonalStage.Id);

        db.VarietyLifecycles.Add(lifecycle);
        db.CropSeasons.Add(season);
        await db.SaveChangesAsync();

        return new TestTaskEnvironment(
            seededPlant.OrchardId,
            zone.Id,
            row.Id,
            plant.Id,
            seededPlant.VarietyId,
            season.Id,
            stage.Id,
            season,
            stage,
            zone,
            row,
            plant);
    }

    private async Task<CareTask> SeedCareTaskAsync(
        TestTaskEnvironment env,
        DateOnly executionDate,
        TaskCompletionPayload? completionPayload = null,
        CareTaskStatus status = CareTaskStatus.Scheduled,
        Worker? worker = null)
    {
        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var taskResult = CareTask.CreateRoutine(
            env.OrchardId,
            env.CropSeasonId,
            env.CropSeasonStageId,
            CareTaskTargetScope.Zone,
            executionDate,
            worker is null ? CareTaskExecutionMethod.Personal : CareTaskExecutionMethod.Worker,
            cropSeason: env.Season,
            cropSeasonStage: env.Stage,
            targetZoneId: env.ZoneId,
            targetZone: env.Zone);

        Assert.That(taskResult.IsSuccess, Is.True, $"CreateRoutine CareTask failed: {taskResult.Error?.Code}");
        var task = taskResult.Value;

        if (worker is not null)
        {
            db.Workers.Add(worker);
            Assert.That(task.ActivateInvitation($"hash-{Guid.NewGuid():N}", "protected").IsSuccess, Is.True);
            Assert.That(task.JoinWorker(worker, TimeProvider.System.GetUtcNow().AddHours(-6)).IsSuccess, Is.True);
        }

        if (status != CareTaskStatus.Scheduled)
        {
            db.Entry(task).Property(t => t.Status).CurrentValue = status;
        }

        if (completionPayload != null)
        {
            db.Entry(task).Property(t => t.CompletionPayload).CurrentValue = completionPayload;
        }

        db.CareTasks.Add(task);
        await db.SaveChangesAsync();
        return task;
    }

    private async Task<Attachment> SeedWorkerPhotoAsync(
        CareTask task, Guid workerId, string fileName, long fileSize, DateTimeOffset uploadedAt)
    {
        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var session = await db.WorkerPortalSessions.SingleOrDefaultAsync(s => s.CareTaskId == task.Id);
        if (session is null)
        {
            session = WorkerPortalSession.CreateWorkerTask(Guid.NewGuid(), task.Id, workerId,
                task.AssignedWorkers.Single().Id, 1, "fixture", "fixture", Guid.NewGuid(),
                uploadedAt.AddMinutes(-5), uploadedAt.AddHours(6));
            db.WorkerPortalSessions.Add(session);
        }

        var key = $"care-tasks/{task.Id}/{Guid.NewGuid():N}.jpg";
        var attachment = Attachment.Create("CareTask", task.Id, FileType.Photo, DocumentKind.CompletionPhoto,
            key, fileName, "image/jpeg", fileSize, null, ActorType.WorkerToken, uploadedAt);
        var reservation = TaskPhotoUploadReservation.CreateReserved(task.Id, workerId, null, key, fileSize,
            Guid.NewGuid(), Guid.NewGuid(), uploadedAt, uploadedAt.AddHours(1), ActorType.WorkerToken, session.Id, 1);
        reservation.MarkCommitted(attachment.Id, new string('a', 64), fileSize);
        reservation.MarkReferenced(uploadedAt);
        db.Attachments.Add(attachment);
        db.WorkerPhotoBindings.Add(WorkerPhotoBinding.Create(attachment.Id, task.Id, workerId, session.Id, 1, uploadedAt));
        db.TaskPhotoUploadReservations.Add(reservation);
        await db.SaveChangesAsync();
        return attachment;
    }

    private async Task<Attachment> SeedAttachmentAsync(
        Guid taskId,
        Guid uploaderId,
        DocumentKind documentKind = DocumentKind.CompletionPhoto,
        FileType fileType = FileType.Photo,
        ActorType actorType = ActorType.User,
        string entityType = "CareTask",
        Guid? overrideEntityId = null,
        string? fileName = null,
        long fileSize = 2048,
        DateTimeOffset? uploadedAt = null)
    {
        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var id = Guid.NewGuid();
        var uploadTime = uploadedAt ?? DateTimeOffset.UtcNow;
        var name = fileName ?? $"photo_{id:N}[..8].jpg";
        var attachment = Attachment.Create(
            entityType,
            overrideEntityId ?? taskId,
            fileType,
            documentKind,
            $"care-tasks/{taskId}/{id:N}.jpg",
            name,
            "image/jpeg",
            fileSize,
            uploaderId,
            actorType,
            uploadTime);

        db.Attachments.Add(attachment);
        await db.SaveChangesAsync();
        return attachment;
    }

    private async Task AttachPayloadAsync(Guid taskId, TaskCompletionPayload payload)
    {
        using var scope = _testFactory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var task = await db.CareTasks.SingleAsync(t => t.Id == taskId);
        db.Entry(task).Property(t => t.CompletionPayload).CurrentValue = payload;
        db.Entry(task).Property(t => t.CompletionRevision).CurrentValue = checked(task.CompletionRevision + 1L);
        await db.SaveChangesAsync();
    }

    #endregion

    #region IT-ATT-001..002: Task-Scoped Attachment Repository Persistence

    [Test]
    public async Task IT_ATT_001_AttachmentRepository_PersistsEntityAfterExplicitSave_AndRetrievesViaTaskScopedGetByIdAndTaskIdAsync()
    {
        // Arrange
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId);
        var today = PlantSpatialSeeder.VietnamToday();
        var task = await SeedCareTaskAsync(env, today);
        var uploadedAt = DateTimeOffset.UtcNow;

        var attachment = Attachment.Create(
            "CareTask",
            task.Id,
            FileType.Photo,
            DocumentKind.CompletionPhoto,
            $"care-tasks/{task.Id}/photo-01.jpg",
            "photo-01.jpg",
            "image/jpeg",
            4096,
            ownerId,
            ActorType.User,
            uploadedAt);

        // Act 1: Add via repository and commit explicitly via context
        using (var writeScope = _testFactory.Services.CreateScope())
        {
            var repo = writeScope.ServiceProvider.GetRequiredService<IAttachmentRepository>();
            var db = writeScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            await repo.AddAsync(attachment);
            await db.SaveChangesAsync();
        }

        // Act 2 & Assert: Retrieve in fresh context using task-scoped lookup
        using (var readScope = _testFactory.Services.CreateScope())
        {
            var repo = readScope.ServiceProvider.GetRequiredService<IAttachmentRepository>();

            var reloaded = await repo.GetByIdAndTaskIdAsync(attachment.Id, task.Id);
            Assert.That(reloaded, Is.Not.Null, "Persisted attachment must be retrieved by matching ID and TaskId.");

            Assert.Multiple(() =>
            {
                Assert.That(reloaded!.Id, Is.EqualTo(attachment.Id));
                Assert.That(reloaded.EntityType, Is.EqualTo("CareTask"));
                Assert.That(reloaded.EntityId, Is.EqualTo(task.Id));
                Assert.That(reloaded.FileType, Is.EqualTo(FileType.Photo));
                Assert.That(reloaded.DocumentKind, Is.EqualTo(DocumentKind.CompletionPhoto));
                Assert.That(reloaded.FileName, Is.EqualTo("photo-01.jpg"));
                Assert.That(reloaded.ContentType, Is.EqualTo("image/jpeg"));
                Assert.That(reloaded.FileSize, Is.EqualTo(4096));
                Assert.That(reloaded.ActorType, Is.EqualTo(ActorType.User));
                Assert.That(reloaded.UploadedBy, Is.EqualTo(ownerId));
                Assert.That(reloaded.UploadedAt, Is.EqualTo(uploadedAt), "UploadedAt must be persisted and projected accurately.");
            });

            // Act 3: Lookup with foreign TaskId returns null
            var foreignTaskId = Guid.NewGuid();
            var foreignLookup = await repo.GetByIdAndTaskIdAsync(attachment.Id, foreignTaskId);
            Assert.That(foreignLookup, Is.Null, "Lookup with non-matching taskId must return null (anti-IDOR).");
        }
    }

    [Test]
    public async Task IT_ATT_002_AttachmentRepository_GetByIdsAndTaskIdAsync_ReturnsOnlyMatchingIdsScopedStrictlyToTargetTask()
    {
        // Arrange
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId);
        var today = PlantSpatialSeeder.VietnamToday();
        var task1 = await SeedCareTaskAsync(env, today);
        var task2 = await SeedCareTaskAsync(env, today);

        var attA = await SeedAttachmentAsync(task1.Id, ownerId);
        var attB = await SeedAttachmentAsync(task1.Id, ownerId);
        var attC = await SeedAttachmentAsync(task2.Id, ownerId);

        // Act
        using var scope = _testFactory.Services.CreateScope();
        var repo = scope.ServiceProvider.GetRequiredService<IAttachmentRepository>();

        var results = await repo.GetByIdsAndTaskIdAsync([attA.Id, attB.Id, attC.Id], task1.Id);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(results, Has.Count.EqualTo(2), "Must return exactly 2 attachments belonging to Task 1.");
            Assert.That(results.Select(a => a.Id), Does.Contain(attA.Id));
            Assert.That(results.Select(a => a.Id), Does.Contain(attB.Id));
            Assert.That(results.Select(a => a.Id), Does.Not.Contain(attC.Id), "Record C belonging to Task 2 must be strictly excluded.");
        });
    }

    #endregion

    #region IT-PRJ-001..007: CareTask Detail 2-Step Projection & In-Memory Stitching

    [Test]
    public async Task IT_PRJ_001_GetByIdAsync_WhenCompletionPayloadIsNull_ReturnsNullCurrentCompletionAndEmptyHistory()
    {
        // Arrange: Baseline routine task with TargetScope.Zone and null payload
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId);
        var today = PlantSpatialSeeder.VietnamToday();
        var task = await SeedCareTaskAsync(env, today, completionPayload: null);

        // Act
        using var scope = _testFactory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<ICareTaskQueries>();

        var detail = await queries.GetByIdAsync(task.Id, ownerId, today);

        // Assert Baseline Routine CareTask with TargetScope.Zone and null payload
        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.Id, Is.EqualTo(task.Id));
            Assert.That(detail.MemberOrchardId, Is.EqualTo(env.OrchardId));
            Assert.That(detail.Status, Is.EqualTo(CareTaskStatus.Scheduled));
            Assert.That(detail.TaskType, Is.EqualTo(CareTaskType.RoutineCare));
            Assert.That(detail.TargetScope, Is.EqualTo(CareTaskTargetScope.Zone));
            Assert.That(detail.TargetZoneId, Is.EqualTo(env.ZoneId));
            Assert.That(detail.TargetRowId, Is.Null);
            Assert.That(detail.TargetPlantId, Is.Null);
            Assert.That(detail.ExecutionDate, Is.EqualTo(today));
            Assert.That(detail.ExecutionMethod, Is.EqualTo(CareTaskExecutionMethod.Personal));
            Assert.That(detail.WorkInstructions, Is.Null);
            Assert.That(detail.Notes, Is.Null);
            Assert.That(detail.CropSeasonId, Is.EqualTo(env.CropSeasonId));
            Assert.That(detail.CropSeasonStageId, Is.EqualTo(env.CropSeasonStageId));
            Assert.That(detail.ExpectedCareId, Is.Null);
            Assert.That(detail.FindingId, Is.Null);
            Assert.That(detail.ChosenTreatment, Is.Null);
            Assert.That(detail.CycleIntervalDays, Is.Null);
            Assert.That(detail.IsOverdue, Is.False);
            Assert.That(detail.SpecificPlantIds, Is.Empty, "Baseline zone task must have empty SpecificPlantIds.");
            Assert.That(detail.Resources, Is.Empty, "Baseline zone task must have empty Resources.");
            Assert.That(detail.CurrentCompletion, Is.Null, "CurrentCompletion must be null when payload is null.");
            Assert.That(detail.CompletionHistory, Is.Empty, "CompletionHistory must be empty when payload is null.");
            Assert.That(detail.RowVersion, Is.EqualTo(Convert.ToBase64String(task.RowVersion)),
                "RowVersion must match exact persisted token value from database.");
        });

        // Variant with committed collections: SpecificPlants scope and planned Resources
        var specificTaskResult = CareTask.Create(
            env.OrchardId,
            CareTaskType.RoutineCare,
            CareTaskTargetScope.SpecificPlants,
            today,
            cropSeasonId: env.CropSeasonId,
            cropSeason: env.Season,
            cropSeasonStageId: env.CropSeasonStageId,
            cropSeasonStage: env.Stage,
            targetZoneId: env.ZoneId,
            targetZone: env.Zone,
            specificPlants: [env.Plant],
            workInstructions: "Detailed instructions",
            notes: "Task notes");
        Assert.That(specificTaskResult.IsSuccess, Is.True, $"Create SpecificPlants task failed: {specificTaskResult.Error?.Code}");
        var specificTask = specificTaskResult.Value;

        Guid resourceItemId;
        using (var setupScope = _testFactory.Services.CreateScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var unit = await db.Units.FirstOrDefaultAsync() ?? Unit.Create("Kg", "Kilogram", "kg");
            if (db.Entry(unit).State == EntityState.Detached)
            {
                db.Units.Add(unit);
            }
            var itemResult = InventoryItem.CreateConsumableMaterial(env.OrchardId, $"Item-{Guid.NewGuid():N}"[..8], unit.Id);
            Assert.That(itemResult.IsSuccess, Is.True);
            var item = itemResult.Value;
            db.InventoryItems.Add(item);

            resourceItemId = item.Id;
            var addResourceResult = specificTask.AddPlannedResource(item, 10m, DateTimeOffset.UtcNow);
            Assert.That(addResourceResult.IsSuccess, Is.True, $"AddPlannedResource failed: {addResourceResult.Error?.Code}");

            db.CareTasks.Add(specificTask);
            await db.SaveChangesAsync();
        }

        var detailSpecific = await queries.GetByIdAsync(specificTask.Id, ownerId, today);
        Assert.That(detailSpecific, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detailSpecific!.Id, Is.EqualTo(specificTask.Id));
            Assert.That(detailSpecific.TargetScope, Is.EqualTo(CareTaskTargetScope.SpecificPlants));
            Assert.That(detailSpecific.TargetZoneId, Is.EqualTo(env.ZoneId));
            Assert.That(detailSpecific.TargetRowId, Is.Null);
            Assert.That(detailSpecific.TargetPlantId, Is.Null);
            Assert.That(detailSpecific.WorkInstructions, Is.EqualTo("Detailed instructions"));
            Assert.That(detailSpecific.Notes, Is.EqualTo("Task notes"));
            Assert.That(detailSpecific.SpecificPlantIds, Is.EqualTo(new[] { env.Plant.Id }),
                "SpecificPlantIds collection must match committed specific plant IDs.");
            Assert.That(detailSpecific.Resources, Has.Count.EqualTo(1),
                "Resources collection must match committed planned resources.");
            Assert.That(detailSpecific.Resources[0].InventoryItemId, Is.EqualTo(resourceItemId));
            Assert.That(detailSpecific.Resources[0].PlannedQuantity, Is.EqualTo(10m));
            Assert.That(detailSpecific.Resources[0].ReservedQuantity, Is.EqualTo(10m));
            Assert.That(detailSpecific.RowVersion, Is.EqualTo(Convert.ToBase64String(specificTask.RowVersion)),
                "RowVersion must match exact persisted token value from database.");
            Assert.That(detailSpecific.CurrentCompletion, Is.Null);
            Assert.That(detailSpecific.CompletionHistory, Is.Empty);
        });
    }

    [Test]
    public async Task IT_PRJ_002A_GetByIdAsync_FullBinding_WhenInvalidDocumentKind_OmitsFromBothCurrentAndHistory()
    {
        // Arrange (FindingPhoto != CompletionPhoto; all other 5 bindings valid including EntityId == task.Id)
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId);
        var today = PlantSpatialSeeder.VietnamToday();
        var task = await SeedCareTaskAsync(env, today, status: CareTaskStatus.Completed);

        // Seed attachments with EntityId matching task.Id
        var photoCur = await SeedAttachmentAsync(task.Id, ownerId, documentKind: DocumentKind.FindingPhoto);
        var photoHist = await SeedAttachmentAsync(task.Id, ownerId, documentKind: DocumentKind.FindingPhoto);

        // Precondition: EntityId equals task.Id, all other attributes valid, ONLY DocumentKind is invalid
        Assert.Multiple(() =>
        {
            Assert.That(photoCur.EntityId, Is.EqualTo(task.Id), "Precondition: photoCur EntityId must equal task.Id");
            Assert.That(photoCur.EntityType, Is.EqualTo("CareTask"));
            Assert.That(photoCur.FileType, Is.EqualTo(FileType.Photo));
            Assert.That(photoCur.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(photoCur.DocumentKind, Is.EqualTo(DocumentKind.FindingPhoto));

            Assert.That(photoHist.EntityId, Is.EqualTo(task.Id), "Precondition: photoHist EntityId must equal task.Id");
            Assert.That(photoHist.DocumentKind, Is.EqualTo(DocumentKind.FindingPhoto));
        });

        var curRecord = TaskCompletionRecord.Restore(
            DateTimeOffset.UtcNow, null, "Notes cur", [photoCur.Id]);
        var histRecord = TaskCompletionRecord.Restore(
            DateTimeOffset.UtcNow.AddDays(-1), null, "Notes hist", [photoHist.Id], reworkReason: "Rework 1");

        var payload = new TaskCompletionPayload(curRecord, [histRecord]);
        await AttachPayloadAsync(task.Id, payload);

        // Act
        using var scope = _testFactory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<ICareTaskQueries>();

        var detail = await queries.GetByIdAsync(task.Id, ownerId, today);

        // Assert
        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.CurrentCompletion, Is.Not.Null, "CurrentCompletion record must be preserved.");
            Assert.That(detail.CurrentCompletion!.Photos, Is.Empty, "Invalid DocumentKind photo must be excluded from Current.");
            Assert.That(detail.CurrentCompletion.CompletionNotes, Is.EqualTo("Notes cur"));

            Assert.That(detail.CompletionHistory, Has.Count.EqualTo(1), "CompletionHistory record must be preserved.");
            Assert.That(detail.CompletionHistory[0].Photos, Is.Empty, "Invalid DocumentKind photo must be excluded from History.");
            Assert.That(detail.CompletionHistory[0].ReworkReason, Is.EqualTo("Rework 1"));
            Assert.That(detail.CompletionHistory[0].CompletionNotes, Is.EqualTo("Notes hist"));
        });
    }

    [Test]
    public async Task IT_PRJ_002B_GetByIdAsync_FullBinding_WhenInvalidFileType_OmitsFromBothCurrentAndHistory()
    {
        // Arrange (Document != Photo; all other 5 bindings valid including EntityId == task.Id)
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId);
        var today = PlantSpatialSeeder.VietnamToday();
        var task = await SeedCareTaskAsync(env, today, status: CareTaskStatus.Completed);

        var photoCur = await SeedAttachmentAsync(task.Id, ownerId, fileType: FileType.Document);
        var photoHist = await SeedAttachmentAsync(task.Id, ownerId, fileType: FileType.Document);

        Assert.Multiple(() =>
        {
            Assert.That(photoCur.EntityId, Is.EqualTo(task.Id), "Precondition: photoCur EntityId must equal task.Id");
            Assert.That(photoCur.EntityType, Is.EqualTo("CareTask"));
            Assert.That(photoCur.FileType, Is.EqualTo(FileType.Document));
            Assert.That(photoCur.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(photoCur.DocumentKind, Is.EqualTo(DocumentKind.CompletionPhoto));

            Assert.That(photoHist.EntityId, Is.EqualTo(task.Id), "Precondition: photoHist EntityId must equal task.Id");
            Assert.That(photoHist.FileType, Is.EqualTo(FileType.Document));
        });

        var curRecord = TaskCompletionRecord.Restore(DateTimeOffset.UtcNow, null, "Notes cur", [photoCur.Id]);
        var histRecord = TaskCompletionRecord.Restore(DateTimeOffset.UtcNow.AddDays(-1), null, "Notes hist", [photoHist.Id], reworkReason: "Rework 1");
        var payload = new TaskCompletionPayload(curRecord, [histRecord]);
        await AttachPayloadAsync(task.Id, payload);

        // Act
        using var scope = _testFactory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<ICareTaskQueries>();

        var detail = await queries.GetByIdAsync(task.Id, ownerId, today);

        // Assert
        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.CurrentCompletion, Is.Not.Null, "CurrentCompletion record must be preserved.");
            Assert.That(detail.CurrentCompletion!.Photos, Is.Empty, "Invalid FileType photo must be excluded from Current.");
            Assert.That(detail.CurrentCompletion.CompletionNotes, Is.EqualTo("Notes cur"));

            Assert.That(detail.CompletionHistory, Has.Count.EqualTo(1), "CompletionHistory record must be preserved.");
            Assert.That(detail.CompletionHistory[0].Photos, Is.Empty, "Invalid FileType photo must be excluded from History.");
            Assert.That(detail.CompletionHistory[0].ReworkReason, Is.EqualTo("Rework 1"));
            Assert.That(detail.CompletionHistory[0].CompletionNotes, Is.EqualTo("Notes hist"));
        });
    }

    [Test]
    public async Task IT_PRJ_002C_GetByIdAsync_FullBinding_WhenInvalidActorType_OmitsFromBothCurrentAndHistory()
    {
        // Arrange (BackgroundJob != User; all other 5 bindings valid including EntityId == task.Id)
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId);
        var today = PlantSpatialSeeder.VietnamToday();
        var task = await SeedCareTaskAsync(env, today, status: CareTaskStatus.Completed);

        var photoCur = await SeedAttachmentAsync(task.Id, ownerId, actorType: ActorType.BackgroundJob);
        var photoHist = await SeedAttachmentAsync(task.Id, ownerId, actorType: ActorType.BackgroundJob);

        Assert.Multiple(() =>
        {
            Assert.That(photoCur.EntityId, Is.EqualTo(task.Id), "Precondition: photoCur EntityId must equal task.Id");
            Assert.That(photoCur.EntityType, Is.EqualTo("CareTask"));
            Assert.That(photoCur.FileType, Is.EqualTo(FileType.Photo));
            Assert.That(photoCur.ActorType, Is.EqualTo(ActorType.BackgroundJob));
            Assert.That(photoCur.DocumentKind, Is.EqualTo(DocumentKind.CompletionPhoto));

            Assert.That(photoHist.EntityId, Is.EqualTo(task.Id), "Precondition: photoHist EntityId must equal task.Id");
            Assert.That(photoHist.ActorType, Is.EqualTo(ActorType.BackgroundJob));
        });

        var curRecord = TaskCompletionRecord.Restore(DateTimeOffset.UtcNow, null, "Notes cur", [photoCur.Id]);
        var histRecord = TaskCompletionRecord.Restore(DateTimeOffset.UtcNow.AddDays(-1), null, "Notes hist", [photoHist.Id], reworkReason: "Rework 1");
        var payload = new TaskCompletionPayload(curRecord, [histRecord]);
        await AttachPayloadAsync(task.Id, payload);

        // Act
        using var scope = _testFactory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<ICareTaskQueries>();

        var detail = await queries.GetByIdAsync(task.Id, ownerId, today);

        // Assert
        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.CurrentCompletion, Is.Not.Null, "CurrentCompletion record must be preserved.");
            Assert.That(detail.CurrentCompletion!.Photos, Is.Empty, "Invalid ActorType photo must be excluded from Current.");
            Assert.That(detail.CurrentCompletion.CompletionNotes, Is.EqualTo("Notes cur"));

            Assert.That(detail.CompletionHistory, Has.Count.EqualTo(1), "CompletionHistory record must be preserved.");
            Assert.That(detail.CompletionHistory[0].Photos, Is.Empty, "Invalid ActorType photo must be excluded from History.");
            Assert.That(detail.CompletionHistory[0].ReworkReason, Is.EqualTo("Rework 1"));
            Assert.That(detail.CompletionHistory[0].CompletionNotes, Is.EqualTo("Notes hist"));
        });
    }

    [Test]
    public async Task IT_PRJ_002D_GetByIdAsync_FullBinding_WhenInvalidEntityType_OmitsFromBothCurrentAndHistory()
    {
        // Arrange (MemberOrchard != CareTask; EntityId matches task.Id and all other attributes valid)
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId);
        var today = PlantSpatialSeeder.VietnamToday();
        var task = await SeedCareTaskAsync(env, today, status: CareTaskStatus.Completed);

        var photoCur = await SeedAttachmentAsync(task.Id, ownerId, entityType: "MemberOrchard", overrideEntityId: task.Id);
        var photoHist = await SeedAttachmentAsync(task.Id, ownerId, entityType: "MemberOrchard", overrideEntityId: task.Id);

        Assert.Multiple(() =>
        {
            Assert.That(photoCur.EntityId, Is.EqualTo(task.Id), "Precondition: photoCur EntityId must equal task.Id");
            Assert.That(photoCur.EntityType, Is.EqualTo("MemberOrchard"));
            Assert.That(photoCur.FileType, Is.EqualTo(FileType.Photo));
            Assert.That(photoCur.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(photoCur.DocumentKind, Is.EqualTo(DocumentKind.CompletionPhoto));

            Assert.That(photoHist.EntityId, Is.EqualTo(task.Id), "Precondition: photoHist EntityId must equal task.Id");
            Assert.That(photoHist.EntityType, Is.EqualTo("MemberOrchard"));
        });

        var curRecord = TaskCompletionRecord.Restore(DateTimeOffset.UtcNow, null, "Notes cur", [photoCur.Id]);
        var histRecord = TaskCompletionRecord.Restore(DateTimeOffset.UtcNow.AddDays(-1), null, "Notes hist", [photoHist.Id], reworkReason: "Rework 1");
        var payload = new TaskCompletionPayload(curRecord, [histRecord]);
        await AttachPayloadAsync(task.Id, payload);

        // Act
        using var scope = _testFactory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<ICareTaskQueries>();

        var detail = await queries.GetByIdAsync(task.Id, ownerId, today);

        // Assert
        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.CurrentCompletion, Is.Not.Null, "CurrentCompletion record must be preserved.");
            Assert.That(detail.CurrentCompletion!.Photos, Is.Empty, "Invalid EntityType photo must be excluded from Current.");
            Assert.That(detail.CurrentCompletion.CompletionNotes, Is.EqualTo("Notes cur"));

            Assert.That(detail.CompletionHistory, Has.Count.EqualTo(1), "CompletionHistory record must be preserved.");
            Assert.That(detail.CompletionHistory[0].Photos, Is.Empty, "Invalid EntityType photo must be excluded from History.");
            Assert.That(detail.CompletionHistory[0].ReworkReason, Is.EqualTo("Rework 1"));
            Assert.That(detail.CompletionHistory[0].CompletionNotes, Is.EqualTo("Notes hist"));
        });
    }

    [Test]
    public async Task IT_PRJ_002E_GetByIdAsync_FullBinding_WhenForeignEntityId_OmitsFromBothCurrentAndHistory()
    {
        // Arrange (EntityId != taskId; all other 5 bindings valid)
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId);
        var today = PlantSpatialSeeder.VietnamToday();
        var task = await SeedCareTaskAsync(env, today, status: CareTaskStatus.Completed);
        var foreignTaskId = Guid.NewGuid();

        var photoCur = await SeedAttachmentAsync(task.Id, ownerId, overrideEntityId: foreignTaskId);
        var photoHist = await SeedAttachmentAsync(task.Id, ownerId, overrideEntityId: foreignTaskId);

        Assert.Multiple(() =>
        {
            Assert.That(photoCur.EntityId, Is.EqualTo(foreignTaskId));
            Assert.That(photoCur.EntityId, Is.Not.EqualTo(task.Id), "Precondition: photoCur EntityId must not equal task.Id");
            Assert.That(photoCur.EntityType, Is.EqualTo("CareTask"));
            Assert.That(photoCur.FileType, Is.EqualTo(FileType.Photo));
            Assert.That(photoCur.ActorType, Is.EqualTo(ActorType.User));
            Assert.That(photoCur.DocumentKind, Is.EqualTo(DocumentKind.CompletionPhoto));

            Assert.That(photoHist.EntityId, Is.EqualTo(foreignTaskId));
            Assert.That(photoHist.EntityId, Is.Not.EqualTo(task.Id));
        });

        var curRecord = TaskCompletionRecord.Restore(DateTimeOffset.UtcNow, null, "Notes cur", [photoCur.Id]);
        var histRecord = TaskCompletionRecord.Restore(DateTimeOffset.UtcNow.AddDays(-1), null, "Notes hist", [photoHist.Id], reworkReason: "Rework 1");
        var payload = new TaskCompletionPayload(curRecord, [histRecord]);
        await AttachPayloadAsync(task.Id, payload);

        // Act
        using var scope = _testFactory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<ICareTaskQueries>();

        var detail = await queries.GetByIdAsync(task.Id, ownerId, today);

        // Assert
        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.CurrentCompletion, Is.Not.Null, "CurrentCompletion record must be preserved.");
            Assert.That(detail.CurrentCompletion!.Photos, Is.Empty, "Foreign EntityId photo must be omitted from Current.");
            Assert.That(detail.CurrentCompletion.CompletionNotes, Is.EqualTo("Notes cur"));

            Assert.That(detail.CompletionHistory, Has.Count.EqualTo(1), "CompletionHistory record must be preserved.");
            Assert.That(detail.CompletionHistory[0].Photos, Is.Empty, "Foreign EntityId photo must be omitted from History.");
            Assert.That(detail.CompletionHistory[0].ReworkReason, Is.EqualTo("Rework 1"));
            Assert.That(detail.CompletionHistory[0].CompletionNotes, Is.EqualTo("Notes hist"));
        });
    }

    [Test]
    public async Task IT_PRJ_003A_GetByIdAsync_StagingPhotoIsolation_UnreferencedPhotosOmittedFromBothCurrentAndHistory()
    {
        // Arrange
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId);
        var today = PlantSpatialSeeder.VietnamToday();
        var targetTaskId = Guid.NewGuid();

        var referencedCur = await SeedAttachmentAsync(targetTaskId, ownerId);
        var referencedHist = await SeedAttachmentAsync(targetTaskId, ownerId);

        // 2 Unreferenced staging photos belonging to the same task
        var unreferencedStaging1 = await SeedAttachmentAsync(targetTaskId, ownerId);
        var unreferencedStaging2 = await SeedAttachmentAsync(targetTaskId, ownerId);

        var curRecord = TaskCompletionRecord.Restore(DateTimeOffset.UtcNow, null, "Current", [referencedCur.Id]);
        var histRecord = TaskCompletionRecord.Restore(DateTimeOffset.UtcNow.AddDays(-1), null, "History", [referencedHist.Id], reworkReason: "Rework");
        var payload = new TaskCompletionPayload(curRecord, [histRecord]);

        var task = await SeedCareTaskAsync(env, today, completionPayload: payload, status: CareTaskStatus.Completed);

        // Fix entity id of attachments to match task.Id
        using (var fixScope = _testFactory.Services.CreateScope())
        {
            var db = fixScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var atts = await db.Attachments.Where(a => a.EntityId == targetTaskId).ToListAsync();
            foreach (var a in atts)
            {
                db.Entry(a).Property(x => x.EntityId).CurrentValue = task.Id;
            }
            await db.SaveChangesAsync();
        }

        // Act
        using var scope = _testFactory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<ICareTaskQueries>();

        var detail = await queries.GetByIdAsync(task.Id, ownerId, today);

        // Assert
        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.CurrentCompletion!.Photos, Has.Count.EqualTo(1));
            Assert.That(detail.CurrentCompletion.Photos[0].PhotoId, Is.EqualTo(referencedCur.Id));

            Assert.That(detail.CompletionHistory[0].Photos, Has.Count.EqualTo(1));
            Assert.That(detail.CompletionHistory[0].Photos[0].PhotoId, Is.EqualTo(referencedHist.Id));

            // Staging photo IDs must not appear anywhere
            var allProjectedPhotoIds = detail.CurrentCompletion.Photos.Select(p => p.PhotoId)
                .Concat(detail.CompletionHistory.SelectMany(h => h.Photos.Select(p => p.PhotoId)))
                .ToList();

            Assert.That(allProjectedPhotoIds, Does.Not.Contain(unreferencedStaging1.Id));
            Assert.That(allProjectedPhotoIds, Does.Not.Contain(unreferencedStaging2.Id));
        });
    }

    [Test]
    public async Task IT_PRJ_003B_GetByIdAsync_FailSoftInnerJoin_MissingPhotoAttachmentOmittedFromBothCurrentAndHistory()
    {
        // Arrange
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId);
        var today = PlantSpatialSeeder.VietnamToday();
        var task = await SeedCareTaskAsync(env, today, status: CareTaskStatus.Completed);

        var existingCur = await SeedAttachmentAsync(task.Id, ownerId, fileName: "cur-existing.jpg", fileSize: 3000);
        var missingCurId = Guid.NewGuid();

        var existingHist = await SeedAttachmentAsync(task.Id, ownerId, fileName: "hist-existing.jpg", fileSize: 4000);
        var missingHistId = Guid.NewGuid();

        var curCompletedAt = DateTimeOffset.UtcNow;
        var histCompletedAt = DateTimeOffset.UtcNow.AddDays(-1);
        var reworkDate = DateTimeOffset.UtcNow.AddHours(-12);

        var curRecord = TaskCompletionRecord.Restore(
            curCompletedAt, null, "Cur notes", [existingCur.Id, missingCurId]);
        var histRecord = TaskCompletionRecord.Restore(
            histCompletedAt, null, "Hist notes", [existingHist.Id, missingHistId], reworkReason: "Rework", reworkRequestedAt: reworkDate, reworkRequestedByUserId: ownerId);

        var payload = new TaskCompletionPayload(curRecord, [histRecord]);
        await AttachPayloadAsync(task.Id, payload);

        // Act & Assert (Must not throw exception)
        using var scope = _testFactory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<ICareTaskQueries>();

        CareTaskDetailResponse? detail = null;
        Assert.DoesNotThrowAsync(async () =>
        {
            detail = await queries.GetByIdAsync(task.Id, ownerId, today);
        });

        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            // Assert CurrentCompletion metadata is preserved while missing photo is omitted
            Assert.That(detail!.CurrentCompletion, Is.Not.Null, "CurrentCompletion record must be preserved.");
            Assert.That(detail.CurrentCompletion!.CompletedAt, Is.EqualTo(curCompletedAt));
            Assert.That(detail.CurrentCompletion.CompletedByWorkerId, Is.Null);
            Assert.That(detail.CurrentCompletion.CompletionNotes, Is.EqualTo("Cur notes"));
            Assert.That(detail.CurrentCompletion.Photos, Has.Count.EqualTo(1));
            Assert.That(detail.CurrentCompletion.Photos[0].PhotoId, Is.EqualTo(existingCur.Id));
            Assert.That(detail.CurrentCompletion.Photos[0].FileName, Is.EqualTo(existingCur.FileName));
            Assert.That(detail.CurrentCompletion.Photos[0].ContentType, Is.EqualTo(existingCur.ContentType));
            Assert.That(detail.CurrentCompletion.Photos[0].FileSize, Is.EqualTo(existingCur.FileSize));
            Assert.That(detail.CurrentCompletion.Photos[0].UploadedAt, Is.EqualTo(existingCur.UploadedAt));
            Assert.That(detail.CurrentCompletion.Photos[0].DownloadUrl, Is.EqualTo($"/api/care-tasks/{task.Id}/photos/{existingCur.Id}"));

            // Assert CompletionHistory metadata is preserved while missing photo is omitted
            Assert.That(detail.CompletionHistory, Has.Count.EqualTo(1), "CompletionHistory record must be preserved.");
            Assert.That(detail.CompletionHistory[0].CompletedAt, Is.EqualTo(histCompletedAt));
            Assert.That(detail.CompletionHistory[0].CompletedByWorkerId, Is.Null);
            Assert.That(detail.CompletionHistory[0].CompletionNotes, Is.EqualTo("Hist notes"));
            Assert.That(detail.CompletionHistory[0].ReworkReason, Is.EqualTo("Rework"));
            Assert.That(detail.CompletionHistory[0].ReworkRequestedAt, Is.EqualTo(reworkDate));
            Assert.That(detail.CompletionHistory[0].ReworkRequestedByUserId, Is.EqualTo(ownerId));
            Assert.That(detail.CompletionHistory[0].Photos, Has.Count.EqualTo(1));
            Assert.That(detail.CompletionHistory[0].Photos[0].PhotoId, Is.EqualTo(existingHist.Id));
            Assert.That(detail.CompletionHistory[0].Photos[0].FileName, Is.EqualTo(existingHist.FileName));
            Assert.That(detail.CompletionHistory[0].Photos[0].ContentType, Is.EqualTo(existingHist.ContentType));
            Assert.That(detail.CompletionHistory[0].Photos[0].FileSize, Is.EqualTo(existingHist.FileSize));
            Assert.That(detail.CompletionHistory[0].Photos[0].UploadedAt, Is.EqualTo(existingHist.UploadedAt));
            Assert.That(detail.CompletionHistory[0].Photos[0].DownloadUrl, Is.EqualTo($"/api/care-tasks/{task.Id}/photos/{existingHist.Id}"));
        });
    }

    [Test]
    public async Task IT_PRJ_004A_GetByIdAsync_CurrentOnlyCompletion_ProjectsValidPhotosWithDownloadUrlAndOmitsFileUrl()
    {
        // Arrange
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId);
        var today = PlantSpatialSeeder.VietnamToday();
        var created = Worker.Create(env.OrchardId, "Fixture worker", "0912345678", TimeProvider.System.GetUtcNow().AddHours(-7));
        Assert.That(created.IsSuccess, Is.True);
        var workerId = created.Value.Id;
        var task = await SeedCareTaskAsync(env, today, status: CareTaskStatus.Completed, worker: created.Value);

        var uploadTimeA = TimeProvider.System.GetUtcNow().AddMinutes(-20);
        var uploadTimeB = TimeProvider.System.GetUtcNow().AddMinutes(-10);
        var photoA = await SeedWorkerPhotoAsync(task, workerId, fileName: "complete-a.jpg", fileSize: 2048, uploadedAt: uploadTimeA);
        var photoB = await SeedWorkerPhotoAsync(task, workerId, fileName: "complete-b.jpg", fileSize: 4096, uploadedAt: uploadTimeB);

        var completedAt = TimeProvider.System.GetUtcNow().AddMinutes(-5);
        var curRecord = TaskCompletionRecord.Restore(
            completedAt, workerId, "Complete note", [photoA.Id, photoB.Id]);
        var payload = new TaskCompletionPayload(curRecord, history: null);
        await AttachPayloadAsync(task.Id, payload);

        // Act
        using var scope = _testFactory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<ICareTaskQueries>();

        var detail = await queries.GetByIdAsync(task.Id, ownerId, today);

        // Assert
        Assert.That(detail, Is.Not.Null);
        Assert.That(detail!.CurrentCompletion, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail.CurrentCompletion!.CompletedAt, Is.EqualTo(completedAt));
            Assert.That(detail.CurrentCompletion.CompletedByWorkerId, Is.EqualTo(workerId));
            Assert.That(detail.CurrentCompletion.CompletionNotes, Is.EqualTo("Complete note"));

            Assert.That(detail.CurrentCompletion.Photos, Has.Count.EqualTo(2));
            Assert.That(detail.CurrentCompletion.Photos[0].PhotoId, Is.EqualTo(photoA.Id));
            Assert.That(detail.CurrentCompletion.Photos[0].FileName, Is.EqualTo(photoA.FileName));
            Assert.That(detail.CurrentCompletion.Photos[0].ContentType, Is.EqualTo(photoA.ContentType));
            Assert.That(detail.CurrentCompletion.Photos[0].FileSize, Is.EqualTo(photoA.FileSize));
            Assert.That(detail.CurrentCompletion.Photos[0].UploadedAt, Is.EqualTo(photoA.UploadedAt));
            Assert.That(detail.CurrentCompletion.Photos[0].DownloadUrl, Is.EqualTo($"/api/care-tasks/{task.Id}/photos/{photoA.Id}"));

            Assert.That(detail.CurrentCompletion.Photos[1].PhotoId, Is.EqualTo(photoB.Id));
            Assert.That(detail.CurrentCompletion.Photos[1].FileName, Is.EqualTo(photoB.FileName));
            Assert.That(detail.CurrentCompletion.Photos[1].ContentType, Is.EqualTo(photoB.ContentType));
            Assert.That(detail.CurrentCompletion.Photos[1].FileSize, Is.EqualTo(photoB.FileSize));
            Assert.That(detail.CurrentCompletion.Photos[1].UploadedAt, Is.EqualTo(photoB.UploadedAt));
            Assert.That(detail.CurrentCompletion.Photos[1].DownloadUrl, Is.EqualTo($"/api/care-tasks/{task.Id}/photos/{photoB.Id}"));

            Assert.That(detail.CompletionHistory, Is.Empty);
        });
    }

    [Test]
    public async Task IT_PRJ_004B_GetByIdAsync_HistoryOnlyCompletion_WhenInProgressAfterRework_ProjectsNullCurrentAndPopulatedHistory()
    {
        // Arrange
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId);
        var today = PlantSpatialSeeder.VietnamToday();
        var created = Worker.Create(env.OrchardId, "Fixture worker", "0912345678", TimeProvider.System.GetUtcNow().AddHours(-7));
        Assert.That(created.IsSuccess, Is.True);
        var workerId = created.Value.Id;
        var task = await SeedCareTaskAsync(env, today, status: CareTaskStatus.InProgress, worker: created.Value);

        var upload1 = TimeProvider.System.GetUtcNow().AddHours(-5);
        var upload2 = TimeProvider.System.GetUtcNow().AddHours(-4);
        var photo1 = await SeedWorkerPhotoAsync(task, workerId, fileName: "rework-1.jpg", fileSize: 1024, uploadedAt: upload1);
        var photo2 = await SeedWorkerPhotoAsync(task, workerId, fileName: "rework-2.jpg", fileSize: 2048, uploadedAt: upload2);

        var completedAt = TimeProvider.System.GetUtcNow().AddHours(-4);
        var reworkDate = DateTimeOffset.UtcNow.AddHours(-2);
        var histRecord = TaskCompletionRecord.Restore(
            completedAt,
            workerId,
            "Initial attempt",
            [photo1.Id, photo2.Id],
            reworkReason: "Needs deeper weeding",
            reworkRequestedAt: reworkDate,
            reworkRequestedByUserId: ownerId);

        var payload = new TaskCompletionPayload(current: null, [histRecord]);
        await AttachPayloadAsync(task.Id, payload);

        // Act
        using var scope = _testFactory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<ICareTaskQueries>();

        var detail = await queries.GetByIdAsync(task.Id, ownerId, today);

        // Assert
        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.CurrentCompletion, Is.Null, "CurrentCompletion must be null when InProgress after rework.");
            Assert.That(detail.CompletionHistory, Has.Count.EqualTo(1));
            Assert.That(detail.CompletionHistory[0].CompletedAt, Is.EqualTo(completedAt));
            Assert.That(detail.CompletionHistory[0].CompletedByWorkerId, Is.EqualTo(workerId));
            Assert.That(detail.CompletionHistory[0].CompletionNotes, Is.EqualTo("Initial attempt"));
            Assert.That(detail.CompletionHistory[0].ReworkReason, Is.EqualTo("Needs deeper weeding"));
            Assert.That(detail.CompletionHistory[0].ReworkRequestedByUserId, Is.EqualTo(ownerId));
            Assert.That(detail.CompletionHistory[0].ReworkRequestedAt, Is.EqualTo(reworkDate));

            Assert.That(detail.CompletionHistory[0].Photos, Has.Count.EqualTo(2));
            Assert.That(detail.CompletionHistory[0].Photos[0].PhotoId, Is.EqualTo(photo1.Id));
            Assert.That(detail.CompletionHistory[0].Photos[0].FileName, Is.EqualTo(photo1.FileName));
            Assert.That(detail.CompletionHistory[0].Photos[0].ContentType, Is.EqualTo(photo1.ContentType));
            Assert.That(detail.CompletionHistory[0].Photos[0].FileSize, Is.EqualTo(photo1.FileSize));
            Assert.That(detail.CompletionHistory[0].Photos[0].UploadedAt, Is.EqualTo(photo1.UploadedAt));
            Assert.That(detail.CompletionHistory[0].Photos[0].DownloadUrl, Is.EqualTo($"/api/care-tasks/{task.Id}/photos/{photo1.Id}"));

            Assert.That(detail.CompletionHistory[0].Photos[1].PhotoId, Is.EqualTo(photo2.Id));
            Assert.That(detail.CompletionHistory[0].Photos[1].FileName, Is.EqualTo(photo2.FileName));
            Assert.That(detail.CompletionHistory[0].Photos[1].ContentType, Is.EqualTo(photo2.ContentType));
            Assert.That(detail.CompletionHistory[0].Photos[1].FileSize, Is.EqualTo(photo2.FileSize));
            Assert.That(detail.CompletionHistory[0].Photos[1].UploadedAt, Is.EqualTo(photo2.UploadedAt));
            Assert.That(detail.CompletionHistory[0].Photos[1].DownloadUrl, Is.EqualTo($"/api/care-tasks/{task.Id}/photos/{photo2.Id}"));
        });
    }

    [Test]
    public async Task IT_PRJ_004C_GetByIdAsync_MultipleHistoryCycles_PreservesArrayOrderAndPhotoIsolationAcrossCycles()
    {
        // Arrange
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId);
        var today = PlantSpatialSeeder.VietnamToday();
        var task = await SeedCareTaskAsync(env, today, status: CareTaskStatus.Completed);

        var photoA = await SeedAttachmentAsync(task.Id, ownerId, fileName: "cycle1-a.jpg", fileSize: 1024);
        var photoB = await SeedAttachmentAsync(task.Id, ownerId, fileName: "cycle1-b.jpg", fileSize: 2048);
        var photoC = await SeedAttachmentAsync(task.Id, ownerId, fileName: "cycle2-c.jpg", fileSize: 3072);
        var photoD = await SeedAttachmentAsync(task.Id, ownerId, fileName: "current-d.jpg", fileSize: 4096);

        var cycle1CompletedAt = DateTimeOffset.UtcNow.AddDays(-3);
        var cycle1ReworkAt = DateTimeOffset.UtcNow.AddDays(-3).AddHours(2);
        var cycle2CompletedAt = DateTimeOffset.UtcNow.AddDays(-2);
        var cycle2ReworkAt = DateTimeOffset.UtcNow.AddDays(-2).AddHours(2);
        var curCompletedAt = DateTimeOffset.UtcNow.AddDays(-1);

        var cycle1 = TaskCompletionRecord.Restore(
            cycle1CompletedAt, null, "Cycle 1", [photoA.Id, photoB.Id], reworkReason: "Rework 1", reworkRequestedAt: cycle1ReworkAt, reworkRequestedByUserId: ownerId);
        var cycle2 = TaskCompletionRecord.Restore(
            cycle2CompletedAt, null, "Cycle 2", [photoC.Id], reworkReason: "Rework 2", reworkRequestedAt: cycle2ReworkAt, reworkRequestedByUserId: ownerId);
        var current = TaskCompletionRecord.Restore(
            curCompletedAt, null, "Current", [photoD.Id]);

        var payload = new TaskCompletionPayload(current, [cycle1, cycle2]);
        await AttachPayloadAsync(task.Id, payload);

        // Act
        using var scope = _testFactory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<ICareTaskQueries>();

        var detail = await queries.GetByIdAsync(task.Id, ownerId, today);

        // Assert
        Assert.That(detail, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(detail!.CompletionHistory, Has.Count.EqualTo(2), "History must contain 2 cycles.");

            // Cycle 1 assertions
            Assert.That(detail.CompletionHistory[0].CompletionNotes, Is.EqualTo("Cycle 1"));
            Assert.That(detail.CompletionHistory[0].ReworkReason, Is.EqualTo("Rework 1"), "Cycle 1 must be first.");
            Assert.That(detail.CompletionHistory[0].ReworkRequestedAt, Is.EqualTo(cycle1ReworkAt));
            Assert.That(detail.CompletionHistory[0].ReworkRequestedByUserId, Is.EqualTo(ownerId));
            Assert.That(detail.CompletionHistory[0].Photos, Has.Count.EqualTo(2));
            Assert.That(detail.CompletionHistory[0].Photos[0].PhotoId, Is.EqualTo(photoA.Id));
            Assert.That(detail.CompletionHistory[0].Photos[0].FileName, Is.EqualTo(photoA.FileName));
            Assert.That(detail.CompletionHistory[0].Photos[0].DownloadUrl, Is.EqualTo($"/api/care-tasks/{task.Id}/photos/{photoA.Id}"));
            Assert.That(detail.CompletionHistory[0].Photos[1].PhotoId, Is.EqualTo(photoB.Id));
            Assert.That(detail.CompletionHistory[0].Photos[1].FileName, Is.EqualTo(photoB.FileName));
            Assert.That(detail.CompletionHistory[0].Photos[1].DownloadUrl, Is.EqualTo($"/api/care-tasks/{task.Id}/photos/{photoB.Id}"));

            // Cycle 2 assertions
            Assert.That(detail.CompletionHistory[1].CompletionNotes, Is.EqualTo("Cycle 2"));
            Assert.That(detail.CompletionHistory[1].ReworkReason, Is.EqualTo("Rework 2"), "Cycle 2 must be second.");
            Assert.That(detail.CompletionHistory[1].ReworkRequestedAt, Is.EqualTo(cycle2ReworkAt));
            Assert.That(detail.CompletionHistory[1].ReworkRequestedByUserId, Is.EqualTo(ownerId));
            Assert.That(detail.CompletionHistory[1].Photos, Has.Count.EqualTo(1));
            Assert.That(detail.CompletionHistory[1].Photos[0].PhotoId, Is.EqualTo(photoC.Id));
            Assert.That(detail.CompletionHistory[1].Photos[0].FileName, Is.EqualTo(photoC.FileName));
            Assert.That(detail.CompletionHistory[1].Photos[0].DownloadUrl, Is.EqualTo($"/api/care-tasks/{task.Id}/photos/{photoC.Id}"));

            // Current completion assertions
            Assert.That(detail.CurrentCompletion, Is.Not.Null);
            Assert.That(detail.CurrentCompletion!.CompletionNotes, Is.EqualTo("Current"));
            Assert.That(detail.CurrentCompletion.Photos, Has.Count.EqualTo(1));
            Assert.That(detail.CurrentCompletion.Photos[0].PhotoId, Is.EqualTo(photoD.Id));
            Assert.That(detail.CurrentCompletion.Photos[0].FileName, Is.EqualTo(photoD.FileName));
            Assert.That(detail.CurrentCompletion.Photos[0].DownloadUrl, Is.EqualTo($"/api/care-tasks/{task.Id}/photos/{photoD.Id}"));
        });
    }

    [Test]
    public async Task IT_PRJ_005A_GetByIdAsync_OwnershipIsolation_ForeignOwnerReturnsNullAndZeroAttachmentQueries()
    {
        // Arrange
        var (_, _, _, _, owner1Id) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, owner2Id) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        var env = await SeedEnvironmentAsync(owner1Id);
        var today = PlantSpatialSeeder.VietnamToday();
        var photo = await SeedAttachmentAsync(Guid.NewGuid(), owner1Id);
        var cur = TaskCompletionRecord.Restore(DateTimeOffset.UtcNow, null, "Notes", [photo.Id]);
        var task = await SeedCareTaskAsync(env, today, completionPayload: new TaskCompletionPayload(cur, null));

        using (var fixScope = _testFactory.Services.CreateScope())
        {
            var db = fixScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var p = await db.Attachments.SingleAsync(a => a.Id == photo.Id);
            db.Entry(p).Property(x => x.EntityId).CurrentValue = task.Id;
            await db.SaveChangesAsync();
        }

        _interceptor.Reset();

        // Act: Query task owned by Owner 1 using Owner 2 ID
        using var scope = _testFactory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<ICareTaskQueries>();

        var detail = await queries.GetByIdAsync(task.Id, owner2Id, today);

        // Assert
        Assert.That(detail, Is.Null, "Foreign owner query must return null (404 masked).");
        Assert.That(_interceptor.AttachmentQueriesCount, Is.EqualTo(0),
            "Step 1 short-circuit must prevent any queries against Attachments table.");
    }

    [Test]
    public async Task IT_PRJ_005B_GetByIdAsync_MissingTaskIsolation_NonExistentTaskIdReturnsNullAndZeroAttachmentQueries()
    {
        // Arrange
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var today = PlantSpatialSeeder.VietnamToday();
        var nonExistentTaskId = Guid.NewGuid();

        _interceptor.Reset();

        // Act: Query random non-existent task ID
        using var scope = _testFactory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<ICareTaskQueries>();

        var detail = await queries.GetByIdAsync(nonExistentTaskId, ownerId, today);

        // Assert
        Assert.That(detail, Is.Null, "Non-existent task query must return null (404 masked).");
        Assert.That(_interceptor.AttachmentQueriesCount, Is.EqualTo(0),
            "Missing task short-circuit must execute zero queries against Attachments table.");
    }

    [Test]
    public async Task IT_PRJ_006_GetById_HttpWire_Returns200WithContractShape_And404ForForeignOrMissingTask()
    {
        // Arrange: Seed Owner 1 task with multiple distinct Current and History photos, and Owner 2 foreign task
        var (ownerToken, _, _, _, owner1Id) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var (_, _, _, _, owner2Id) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);

        var env1 = await SeedEnvironmentAsync(owner1Id);
        var env2 = await SeedEnvironmentAsync(owner2Id);
        var today = PlantSpatialSeeder.VietnamToday();
        var task = await SeedCareTaskAsync(env1, today, status: CareTaskStatus.Completed);
        var foreignTask = await SeedCareTaskAsync(env2, today, status: CareTaskStatus.Scheduled);

        var uploadCur1 = DateTimeOffset.UtcNow.AddMinutes(-30);
        var uploadCur2 = DateTimeOffset.UtcNow.AddMinutes(-20);
        var uploadHist1 = DateTimeOffset.UtcNow.AddDays(-1).AddMinutes(-30);
        var uploadHist2 = DateTimeOffset.UtcNow.AddDays(-1).AddMinutes(-20);

        var photoCur1 = await SeedAttachmentAsync(task.Id, owner1Id, fileName: "wire-cur-1.jpg", fileSize: 2048, uploadedAt: uploadCur1);
        var photoCur2 = await SeedAttachmentAsync(task.Id, owner1Id, fileName: "wire-cur-2.jpg", fileSize: 4096, uploadedAt: uploadCur2);

        var photoHist1 = await SeedAttachmentAsync(task.Id, owner1Id, fileName: "wire-hist-1.jpg", fileSize: 1024, uploadedAt: uploadHist1);
        var photoHist2 = await SeedAttachmentAsync(task.Id, owner1Id, fileName: "wire-hist-2.jpg", fileSize: 3072, uploadedAt: uploadHist2);

        var curCompletedAt = DateTimeOffset.UtcNow.AddMinutes(-10);
        var histCompletedAt = DateTimeOffset.UtcNow.AddDays(-1).AddMinutes(-10);
        var reworkRequestedAt = DateTimeOffset.UtcNow.AddHours(-5);

        var curRecord = TaskCompletionRecord.Restore(curCompletedAt, null, "Wire cur notes", [photoCur1.Id, photoCur2.Id]);
        var histRecord = TaskCompletionRecord.Restore(
            histCompletedAt, null, "Wire hist notes", [photoHist1.Id, photoHist2.Id], reworkReason: "Wire rework reason", reworkRequestedAt: reworkRequestedAt, reworkRequestedByUserId: owner1Id);
        var payload = new TaskCompletionPayload(curRecord, [histRecord]);
        await AttachPayloadAsync(task.Id, payload);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerToken);

        // Act 1: GET owned task
        var response = await _client.GetAsync($"/api/care-tasks/{task.Id}");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));

        var rawJson = await response.Content.ReadAsStringAsync();
        var jsonDoc = JsonNode.Parse(rawJson);
        Assert.That(jsonDoc, Is.Not.Null);

        // Assert wire contract shape, exact photo count, array order, complete photo metadata, and strict omission of internal fileUrl / storage keys
        Assert.Multiple(() =>
        {
            Assert.That(rawJson, Does.Not.Contain("\"fileUrl\"").And.Not.Contain("\"FileUrl\""),
                "Wire JSON contract must conceal internal FileUrl.");
            Assert.That(rawJson, Does.Not.Contain("storageKey").And.Not.Contain("blobKey"),
                "Wire JSON contract must not expose internal storage keys.");

            // CurrentCompletion assertions
            var currentCompletion = jsonDoc!["currentCompletion"];
            Assert.That(currentCompletion, Is.Not.Null);
            Assert.That(currentCompletion!["completionNotes"]?.GetValue<string>(), Is.EqualTo("Wire cur notes"));

            var curPhotos = currentCompletion["photos"]?.AsArray();
            Assert.That(curPhotos, Is.Not.Null);
            Assert.That(curPhotos!.Count, Is.EqualTo(2), "Current completion must contain exactly 2 photos in exact order.");

            Assert.That(curPhotos[0]!["photoId"]?.GetValue<Guid>(), Is.EqualTo(photoCur1.Id));
            Assert.That(curPhotos[0]!["fileName"]?.GetValue<string>(), Is.EqualTo("wire-cur-1.jpg"));
            Assert.That(curPhotos[0]!["contentType"]?.GetValue<string>(), Is.EqualTo("image/jpeg"));
            Assert.That(curPhotos[0]!["fileSize"]?.GetValue<long>(), Is.EqualTo(2048));
            Assert.That(curPhotos[0]!["uploadedAt"]?.GetValue<DateTimeOffset>(), Is.EqualTo(uploadCur1));
            Assert.That(curPhotos[0]!["downloadUrl"]?.GetValue<string>(), Is.EqualTo($"/api/care-tasks/{task.Id}/photos/{photoCur1.Id}"));

            Assert.That(curPhotos[1]!["photoId"]?.GetValue<Guid>(), Is.EqualTo(photoCur2.Id));
            Assert.That(curPhotos[1]!["fileName"]?.GetValue<string>(), Is.EqualTo("wire-cur-2.jpg"));
            Assert.That(curPhotos[1]!["contentType"]?.GetValue<string>(), Is.EqualTo("image/jpeg"));
            Assert.That(curPhotos[1]!["fileSize"]?.GetValue<long>(), Is.EqualTo(4096));
            Assert.That(curPhotos[1]!["uploadedAt"]?.GetValue<DateTimeOffset>(), Is.EqualTo(uploadCur2));
            Assert.That(curPhotos[1]!["downloadUrl"]?.GetValue<string>(), Is.EqualTo($"/api/care-tasks/{task.Id}/photos/{photoCur2.Id}"));

            // CompletionHistory assertions
            var completionHistory = jsonDoc["completionHistory"]?.AsArray();
            Assert.That(completionHistory, Is.Not.Null);
            Assert.That(completionHistory!.Count, Is.EqualTo(1), "Completion history must contain exactly 1 historical cycle.");

            var cycle0 = completionHistory[0];
            Assert.That(cycle0!["completionNotes"]?.GetValue<string>(), Is.EqualTo("Wire hist notes"));
            Assert.That(cycle0["reworkReason"]?.GetValue<string>(), Is.EqualTo("Wire rework reason"));
            Assert.That(cycle0["reworkRequestedByUserId"]?.GetValue<Guid>(), Is.EqualTo(owner1Id));

            var histPhotos = cycle0["photos"]?.AsArray();
            Assert.That(histPhotos, Is.Not.Null);
            Assert.That(histPhotos!.Count, Is.EqualTo(2), "History cycle must contain exactly 2 photos in exact order.");

            Assert.That(histPhotos[0]!["photoId"]?.GetValue<Guid>(), Is.EqualTo(photoHist1.Id));
            Assert.That(histPhotos[0]!["fileName"]?.GetValue<string>(), Is.EqualTo("wire-hist-1.jpg"));
            Assert.That(histPhotos[0]!["contentType"]?.GetValue<string>(), Is.EqualTo("image/jpeg"));
            Assert.That(histPhotos[0]!["fileSize"]?.GetValue<long>(), Is.EqualTo(1024));
            Assert.That(histPhotos[0]!["uploadedAt"]?.GetValue<DateTimeOffset>(), Is.EqualTo(uploadHist1));
            Assert.That(histPhotos[0]!["downloadUrl"]?.GetValue<string>(), Is.EqualTo($"/api/care-tasks/{task.Id}/photos/{photoHist1.Id}"));

            Assert.That(histPhotos[1]!["photoId"]?.GetValue<Guid>(), Is.EqualTo(photoHist2.Id));
            Assert.That(histPhotos[1]!["fileName"]?.GetValue<string>(), Is.EqualTo("wire-hist-2.jpg"));
            Assert.That(histPhotos[1]!["contentType"]?.GetValue<string>(), Is.EqualTo("image/jpeg"));
            Assert.That(histPhotos[1]!["fileSize"]?.GetValue<long>(), Is.EqualTo(3072));
            Assert.That(histPhotos[1]!["uploadedAt"]?.GetValue<DateTimeOffset>(), Is.EqualTo(uploadHist2));
            Assert.That(histPhotos[1]!["downloadUrl"]?.GetValue<string>(), Is.EqualTo($"/api/care-tasks/{task.Id}/photos/{photoHist2.Id}"));
        });

        // Act 2: GET foreign task -> 404 ProblemDetails
        var foreignResponse = await _client.GetAsync($"/api/care-tasks/{foreignTask.Id}");
        Assert.That(foreignResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(foreignResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        var foreignBody = await foreignResponse.Content.ReadAsStringAsync();
        Assert.That(foreignBody, Does.Contain(CareTaskErrors.NotFound(foreignTask.Id).Code));

        // Act 3: GET non-existent task -> 404 ProblemDetails
        var nonExistentTaskId = Guid.NewGuid();
        var missingResponse = await _client.GetAsync($"/api/care-tasks/{nonExistentTaskId}");
        Assert.That(missingResponse.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(missingResponse.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/problem+json"));
        var missingBody = await missingResponse.Content.ReadAsStringAsync();
        Assert.That(missingBody, Does.Contain(CareTaskErrors.NotFound(nonExistentTaskId).Code));
    }

    [Test]
    public async Task IT_PRJ_007_GetByIdAsync_TargetSqlCommandCount_VerifiesOneSqlWithoutPhotosAndTwoSqlWithPhotos()
    {
        // Arrange
        var (_, _, _, _, ownerId) = await _client.CreateAndLoginUserAsync(_factory, Roles.OrchardOwner);
        var env = await SeedEnvironmentAsync(ownerId);
        var today = PlantSpatialSeeder.VietnamToday();

        // 1. Task without photos
        var taskWithoutPhotos = await SeedCareTaskAsync(env, today, completionPayload: null);

        // 2. Task with photos
        var taskWithPhotos = await SeedCareTaskAsync(env, today, status: CareTaskStatus.Completed);
        var photo = await SeedAttachmentAsync(taskWithPhotos.Id, ownerId);
        var cur = TaskCompletionRecord.Restore(DateTimeOffset.UtcNow, null, "Notes", [photo.Id]);
        await AttachPayloadAsync(taskWithPhotos.Id, new TaskCompletionPayload(cur, null));

        using var scope = _testFactory.Services.CreateScope();
        var queries = scope.ServiceProvider.GetRequiredService<ICareTaskQueries>();

        // Act & Assert 1: Window for task without photos must execute exactly 1 SQL command
        _interceptor.Reset();
        var detailWithoutPhotos = await queries.GetByIdAsync(taskWithoutPhotos.Id, ownerId, today);
        Assert.That(detailWithoutPhotos, Is.Not.Null);
        Assert.That(_interceptor.TotalCommands, Is.EqualTo(1),
            "Task without completion photos must execute exactly 1 SQL query (Step 1 only).");

        // Act & Assert 2: Window for task with photos must execute exactly 2 SQL commands
        _interceptor.Reset();
        var detailWithPhotos = await queries.GetByIdAsync(taskWithPhotos.Id, ownerId, today);
        Assert.That(detailWithPhotos, Is.Not.Null);
        Assert.That(_interceptor.TotalCommands, Is.EqualTo(2),
            "Task with completion photos must execute exactly 2 SQL queries (Step 1 scalar + Step 2 batched Attachments).");
    }

    #endregion
}
