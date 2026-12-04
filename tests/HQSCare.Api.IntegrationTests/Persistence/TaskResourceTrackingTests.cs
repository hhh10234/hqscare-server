using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Persistence.OfflineTests;

[TestFixture]
[NonParallelizable]
public sealed class TaskResourceTrackingTests
{
    private static readonly GeometryFactory GeometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateOnly FixedToday = new(2026, 11, 9);
    private static readonly DateTimeOffset FixedNow = new(2026, 11, 9, 8, 0, 0, TimeSpan.Zero);

    private static ApplicationDbContext CreateModelOnlyDbContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(x => x.UseNetTopologySuite())
            .Options;

        return new ApplicationDbContext(options);
    }

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2)
    {
        return GeometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);
    }

    private static CareTask CreateValidCareTask()
    {
        var orchardId = Guid.NewGuid();
        var varietyId = Guid.NewGuid();

        var baselineResult = VarietyLifecycle.Create(orchardId, varietyId, FixedToday, 1);
        Assert.That(baselineResult.IsSuccess, Is.True, "Baseline VarietyLifecycle creation must succeed.");
        var baseline = baselineResult.Value;

        var lStageResult = baseline.AddLifecycleStage(10, "Commercial");
        Assert.That(lStageResult.IsSuccess, Is.True, "Adding lifecycle stage must succeed.");
        var lStage = lStageResult.Value;

        var sStageResult = lStage.AddSeasonalStage(10, "Shooting");
        Assert.That(sStageResult.IsSuccess, Is.True, "Adding seasonal stage must succeed.");
        var sStage = sStageResult.Value;

        var zone = Zone.Create(orchardId, "Zone 1", CreatePolygon(106.0, 10.0, 106.1, 10.1));

        var seasonResult = CropSeason.Create(
            zone.Id,
            varietyId,
            lStage.Id,
            baseline.Id,
            sStage.Id,
            "Season 2026",
            FixedToday,
            baselineLifecycle: baseline,
            zone: zone);
        Assert.That(seasonResult.IsSuccess, Is.True, "CropSeason creation must succeed.");
        var season = seasonResult.Value;

        var stageResult = season.AddStage(sStage.Id, 10, "Stage 1", FixedToday.AddDays(30));
        Assert.That(stageResult.IsSuccess, Is.True, "Adding crop season stage must succeed.");
        var stage = stageResult.Value;

        var taskResult = CareTask.CreateRoutine(
            orchardId,
            season.Id,
            stage.Id,
            CareTaskTargetScope.Zone,
            FixedToday.AddDays(1),
            CareTaskExecutionMethod.Personal,
            cropSeason: season,
            cropSeasonStage: stage,
            targetZoneId: zone.Id,
            targetZone: zone);
        Assert.That(taskResult.IsSuccess, Is.True, "Routine CareTask creation must succeed.");

        return taskResult.Value;
    }

    [Test]
    public void TaskResource_Id_IsConfiguredAsValueGeneratedNever()
    {
        using var db = CreateModelOnlyDbContext();
        var entityType = db.Model.FindEntityType(typeof(TaskResource));
        Assert.That(entityType, Is.Not.Null, "TaskResource entity type must be present in ApplicationDbContext model.");

        var idProperty = entityType.FindProperty(nameof(TaskResource.Id));
        Assert.That(idProperty, Is.Not.Null, "TaskResource.Id property must be present.");
        Assert.That(
            idProperty.ValueGenerated,
            Is.EqualTo(ValueGenerated.Never),
            "TaskResource.Id must be configured with ValueGeneratedNever because primary key GUID is generated client-side by Domain.");
    }

    [Test]
    public void TrackedExistingCareTask_WhenAddingResourceViaDomain_ChangeTrackerDetectsChildAsAdded()
    {
        using var db = CreateModelOnlyDbContext();

        var task = CreateValidCareTask();

        // Attach existing root as Unchanged (representing an existing task loaded from DB)
        db.Attach(task);
        Assert.That(db.Entry(task).State, Is.EqualTo(EntityState.Unchanged));

        var itemResult = InventoryItem.CreateConsumableMaterial(task.MemberOrchardId, "NPK Fertilizer", Guid.NewGuid());
        Assert.That(itemResult.IsSuccess, Is.True, "Consumable material creation must succeed.");
        var item = itemResult.Value;

        var addResult = task.AddPlannedResource(item, 5m, FixedNow);
        Assert.That(addResult.IsSuccess, Is.True, "Adding planned resource must succeed.");

        db.ChangeTracker.DetectChanges();

        var resource = task.Resources.Single();
        var resourceEntry = db.Entry(resource);

        Assert.That(
            resourceEntry.State,
            Is.EqualTo(EntityState.Added),
            "When child TaskResource with client-generated GUID is added to a tracked existing CareTask, EF Core ChangeTracker must mark it as Added (not Modified).");
    }

    [Test]
    public void ExistingTrackedTaskResource_WhenPlannedQuantityUpdated_ChangeTrackerDetectsChildAsModified()
    {
        using var db = CreateModelOnlyDbContext();

        var task = CreateValidCareTask();

        var itemResult = InventoryItem.CreateConsumableMaterial(task.MemberOrchardId, "Agricultural Lime", Guid.NewGuid());
        Assert.That(itemResult.IsSuccess, Is.True, "Consumable material creation must succeed.");
        var item = itemResult.Value;

        var addResult = task.AddPlannedResource(item, 5m, FixedNow);
        Assert.That(addResult.IsSuccess, Is.True, "Adding planned resource must succeed.");

        // Attach graph as Unchanged (representing graph loaded from DB)
        db.Attach(task);
        var resource = task.Resources.Single();
        db.Entry(task).State = EntityState.Unchanged;
        db.Entry(resource).State = EntityState.Unchanged;

        Assert.That(db.Entry(resource).State, Is.EqualTo(EntityState.Unchanged));

        // Update quantity on existing child via Aggregate Root Domain API
        var updateResult = task.UpdatePlannedResourceQuantity(item, 12m, FixedNow);
        Assert.That(updateResult.IsSuccess, Is.True, "Updating planned resource quantity must succeed.");

        db.ChangeTracker.DetectChanges();

        var resourceEntry = db.Entry(resource);
        Assert.That(
            resourceEntry.State,
            Is.EqualTo(EntityState.Modified),
            "Existing TaskResource quantity update must remain Modified without re-inserting as Added.");
        Assert.That(
            db.Entry(task).State,
            Is.EqualTo(EntityState.Unchanged),
            "Parent CareTask state must remain Unchanged when only child resource quantity is modified.");
    }

    [Test]
    public void ModelSnapshot_ComparedToCurrentModel_PreservesClientGeneratedResourceIdWithoutSchemaDrift()
    {
        using var db = new ApplicationDbContext(HistoricalMigrationDatabase.CreateOfflineModelOptions());

        var migrationsAssembly = db.GetService<IMigrationsAssembly>();
        var modelSnapshot = migrationsAssembly.ModelSnapshot;
        Assert.That(modelSnapshot, Is.Not.Null, "IMigrationsAssembly must provide ApplicationDbContextModelSnapshot.");

        var initializer = db.GetService<IModelRuntimeInitializer>();
        var snapshotModel = initializer.Initialize(modelSnapshot!.Model, designTime: true);
        Assert.That(snapshotModel, Is.Not.Null, "ModelSnapshot must build a valid IModel.");

        var designTimeModel = db.GetService<IDesignTimeModel>().Model;
        Assert.That(designTimeModel, Is.Not.Null, "IDesignTimeModel must provide the current design-time IModel.");

        // The pre-Expand migration is the original source of the OnAdd metadata.
        var migrationId = migrationsAssembly.FindMigrationId(nameof(AddNotificationDeduplicationKey));
        Assert.That(migrationId, Is.Not.Null, "The pre-Expand migration must be available.");
        var historicalModel = migrationsAssembly.CreateMigration(
            migrationsAssembly.Migrations[migrationId!], db.Database.ProviderName!).TargetModel;
        var historicalTaskResource = historicalModel.FindEntityType(typeof(TaskResource));
        Assert.That(historicalTaskResource, Is.Not.Null, "TaskResource must exist in the pre-Expand migration model.");
        var historicalId = historicalTaskResource!.FindProperty(nameof(TaskResource.Id));
        Assert.That(historicalId, Is.Not.Null, "TaskResource.Id must exist in the pre-Expand migration model.");

        var currentTaskResource = designTimeModel.FindEntityType(typeof(TaskResource));
        Assert.That(currentTaskResource, Is.Not.Null, "TaskResource must exist in design-time model.");
        var currentId = currentTaskResource!.FindProperty(nameof(TaskResource.Id));
        Assert.That(currentId, Is.Not.Null, "TaskResource.Id must exist in design-time model.");

        var snapshotTaskResource = snapshotModel.FindEntityType(typeof(TaskResource));
        Assert.That(snapshotTaskResource, Is.Not.Null, "TaskResource must exist in ModelSnapshot.");
        var snapshotId = snapshotTaskResource!.FindProperty(nameof(TaskResource.Id));
        Assert.That(snapshotId, Is.Not.Null, "TaskResource.Id must exist in ModelSnapshot.");

        TestContext.Out.WriteLine($"HISTORICAL_TASKRESOURCE_ID_VALUEGENERATED={historicalId!.ValueGenerated}");
        TestContext.Out.WriteLine($"SNAPSHOT_TASKRESOURCE_ID_VALUEGENERATED={snapshotId!.ValueGenerated}");
        TestContext.Out.WriteLine($"CURRENT_TASKRESOURCE_ID_VALUEGENERATED={currentId!.ValueGenerated}");
        TestContext.Progress.WriteLine($"HISTORICAL_TASKRESOURCE_ID_VALUEGENERATED={historicalId!.ValueGenerated}");
        TestContext.Progress.WriteLine($"SNAPSHOT_TASKRESOURCE_ID_VALUEGENERATED={snapshotId!.ValueGenerated}");
        TestContext.Progress.WriteLine($"CURRENT_TASKRESOURCE_ID_VALUEGENERATED={currentId!.ValueGenerated}");

        Assert.That(historicalId.ValueGenerated, Is.EqualTo(ValueGenerated.OnAdd), "The pre-Expand migration model has TaskResource.Id as ValueGenerated.OnAdd.");
        Assert.That(snapshotId.ValueGenerated, Is.EqualTo(ValueGenerated.Never), "ModelSnapshot must preserve the client-generated TaskResource.Id.");
        Assert.That(currentId.ValueGenerated, Is.EqualTo(ValueGenerated.Never), "Current design-time model has TaskResource.Id as ValueGenerated.Never.");

        // Query HasPendingModelChanges via DatabaseFacade extension
        var hasPendingChanges = db.Database.HasPendingModelChanges();
        TestContext.Out.WriteLine($"HAS_PENDING_MODEL_CHANGES={hasPendingChanges}");
        TestContext.Progress.WriteLine($"HAS_PENDING_MODEL_CHANGES={hasPendingChanges}");

        // Query differences via IMigrationsModelDiffer
        var differ = db.GetService<IMigrationsModelDiffer>();
        Assert.That(differ, Is.Not.Null, "IMigrationsModelDiffer must be available.");

        var snapshotRelational = snapshotModel.GetRelationalModel();
        var targetRelational = designTimeModel.GetRelationalModel();

        var hasDifferences = differ.HasDifferences(snapshotRelational, targetRelational);
        var operations = differ.GetDifferences(snapshotRelational, targetRelational);

        TestContext.Out.WriteLine($"DIFFER_HAS_DIFFERENCES={hasDifferences}");
        TestContext.Out.WriteLine($"OPERATIONS_COUNT={operations.Count}");
        TestContext.Progress.WriteLine($"DIFFER_HAS_DIFFERENCES={hasDifferences}");
        TestContext.Progress.WriteLine($"OPERATIONS_COUNT={operations.Count}");

        foreach (var op in operations)
        {
            TestContext.Out.WriteLine($"OPERATION_KIND={op.GetType().Name}");
            TestContext.Progress.WriteLine($"OPERATION_KIND={op.GetType().Name}");
            if (op is Microsoft.EntityFrameworkCore.Migrations.Operations.AlterColumnOperation alterCol)
            {
                TestContext.Out.WriteLine($"ALTER_COLUMN: Table={alterCol.Table}, Schema={alterCol.Schema}, Name={alterCol.Name}, ClrType={alterCol.ClrType.Name}");
                TestContext.Progress.WriteLine($"ALTER_COLUMN: Table={alterCol.Table}, Schema={alterCol.Schema}, Name={alterCol.Name}, ClrType={alterCol.ClrType.Name}");
            }
        }

        // Client-generated IDs must stay consistent with the snapshot without introducing schema drift.
        Assert.That(hasPendingChanges, Is.False, "Relational schema has no pending changes because uniqueidentifier primary key has identical relational mapping.");
        Assert.That(hasDifferences, Is.False, "IMigrationsModelDiffer reports 0 relational schema differences between snapshot and design-time model.");
        Assert.That(operations, Is.Empty, "No migration operations are required because physical table column schema is unchanged.");
    }
}
