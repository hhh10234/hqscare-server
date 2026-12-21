using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class CareTaskModelMetadataTests
{
    private ApplicationDbContext _dbContext = null!;
    private IModel _model = null!;

    [SetUp]
    public void SetUp()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(x => x.UseNetTopologySuite())
            .Options;

        _dbContext = new ApplicationDbContext(options);
        _model = _dbContext.GetService<IDesignTimeModel>().Model;
    }

    [TearDown]
    public void TearDown()
    {
        _dbContext.Dispose();
    }

    [Test]
    public void Batch5Entities_MustBeRegisteredInModel()
    {
        Type[] batch5EntityTypes =
        [
            typeof(Worker),
            typeof(CareTask),
            typeof(CareTaskPlant),
            typeof(CareTaskWorker),
            typeof(TaskResource),
            typeof(ProgressUpdate),
            typeof(InspectionResult),
            typeof(Finding),
            typeof(FindingObservation)
        ];

        Assert.Multiple(() =>
        {
            foreach (var type in batch5EntityTypes)
            {
                var entityType = _model.FindEntityType(type);
                Assert.That(entityType, Is.Not.Null, $"Entity type '{type.Name}' must be registered in DbContext model.");
            }
        });
    }

    [Test]
    public void Batch5Entities_MustDeclareExpectedCheckConstraints()
    {
        Type[] batch5EntityTypes =
        [
            typeof(Worker),
            typeof(CareTask),
            typeof(CareTaskPlant),
            typeof(CareTaskWorker),
            typeof(TaskResource),
            typeof(ProgressUpdate),
            typeof(InspectionResult),
            typeof(Finding),
            typeof(FindingObservation)
        ];

        var declaredCheckConstraintNames = batch5EntityTypes
            .Select(_model.FindEntityType)
            .Where(e => e != null)
            .SelectMany(e => e!.GetCheckConstraints())
            .Select(c => c.Name)
            .ToList();

        string[] expectedCheckConstraintNames =
        [
            "CK_CareTasks_TaskType",
            "CK_CareTasks_TargetScope",
            "CHK_CareTasks_TargetScope",
            "CK_CareTasks_ExecutionMethod",
            "CK_CareTasks_Status",
            "CK_CareTasks_TotalLaborCost_NonNegative",
            "CK_CareTasks_CycleIntervalDays_Positive",
            "CK_TaskResources_PlannedQuantity_Positive",
            "CK_TaskResources_ReservedQuantity_Range",
            "CK_TaskResources_ActualQuantityUsed_NonNegative",
            "CK_TaskResources_ReturnedQuantity_NonNegative",
            "CK_TaskResources_DamagedQuantity_NonNegative",
            "CK_TaskResources_LostQuantity_NonNegative",
            "CK_TaskResources_CostBasisAtPosting_NonNegative",
            "CK_ProgressUpdates_IssueFlag",
            "CK_InspectionResults_Scope",
            "CK_InspectionResults_Result",
            "CHK_InspectionResult_SingleTarget",
            "CK_Findings_AffectedScope",
            "CK_Findings_Status",
            "CHK_Finding_SingleTarget"
        ];

        Assert.Multiple(() =>
        {
            foreach (var expectedName in expectedCheckConstraintNames)
            {
                Assert.That(declaredCheckConstraintNames, Contains.Item(expectedName), $"CHECK constraint '{expectedName}' must be declared.");
            }
        });
    }

    [Test]
    public void CareTask_CHK_TargetScope_MustMatchExactPredicate()
    {
        var careTaskType = _model.FindEntityType(typeof(CareTask))!;
        var chkTargetScope = careTaskType.GetCheckConstraints()
            .FirstOrDefault(c => c.Name == "CHK_CareTasks_TargetScope");

        Assert.That(chkTargetScope, Is.Not.Null, "CHK_CareTasks_TargetScope constraint must exist.");
        Assert.That(chkTargetScope!.Sql, Is.EqualTo(
            "[Status] = 'PendingScheduling' OR " +
            "([TargetScope] = 'Zone' AND [TargetZoneId] IS NOT NULL AND [TargetRowId] IS NULL AND [TargetPlantId] IS NULL) OR " +
            "([TargetScope] = 'Row' AND [TargetRowId] IS NOT NULL AND [TargetZoneId] IS NULL AND [TargetPlantId] IS NULL) OR " +
            "([TargetScope] = 'Plant' AND [TargetPlantId] IS NOT NULL AND [TargetZoneId] IS NULL AND [TargetRowId] IS NULL) OR " +
            "([TargetScope] = 'SpecificPlants' AND [TargetZoneId] IS NOT NULL AND [TargetRowId] IS NULL AND [TargetPlantId] IS NULL)"));
    }

    [Test]
    public void TaskResource_CK_ReservedQuantity_Range_MustMatchExactPredicate()
    {
        var resourceType = _model.FindEntityType(typeof(TaskResource))!;
        var chkReserved = resourceType.GetCheckConstraints()
            .FirstOrDefault(c => c.Name == "CK_TaskResources_ReservedQuantity_Range");

        Assert.That(chkReserved, Is.Not.Null, "CK_TaskResources_ReservedQuantity_Range constraint must exist.");
        Assert.That(chkReserved!.Sql, Is.EqualTo("[ReservedQuantity] >= 0 AND [ReservedQuantity] <= [PlannedQuantity]"));
    }

    [Test]
    public void TaskResource_ReservedQuantity_MustBeRequiredAndDefaultZero()
    {
        var resourceType = _model.FindEntityType(typeof(TaskResource))!;
        var prop = resourceType.FindProperty(nameof(TaskResource.ReservedQuantity));

        Assert.That(prop, Is.Not.Null, "ReservedQuantity property must exist on TaskResource.");
        Assert.Multiple(() =>
        {
            Assert.That(prop!.IsNullable, Is.False, "ReservedQuantity must be NOT NULL.");
            Assert.That(prop.GetDefaultValue(), Is.EqualTo(0m), "ReservedQuantity must have default value 0.");
            Assert.That(prop.GetPrecision(), Is.EqualTo(18), "ReservedQuantity precision must be 18.");
            Assert.That(prop.GetScale(), Is.EqualTo(4), "ReservedQuantity scale must be 4.");
        });
    }

    [Test]
    public void CareTask_LaborCostNote_MustBeOptionalUnicodeWithMaxLength500()
    {
        var careTaskType = _model.FindEntityType(typeof(CareTask))!;
        var prop = careTaskType.FindProperty(nameof(CareTask.LaborCostNote));

        Assert.That(prop, Is.Not.Null, "LaborCostNote property must exist on CareTask.");
        Assert.Multiple(() =>
        {
            Assert.That(prop!.IsNullable, Is.True, "LaborCostNote must be nullable.");
            Assert.That(prop.GetMaxLength(), Is.EqualTo(500), "LaborCostNote max length must be 500.");
            Assert.That(prop.IsUnicode(), Is.Not.False, "LaborCostNote holds user text and must stay nvarchar.");
        });
    }

    [Test]
    public void Batch5Entities_MustDeclareFilteredAndCompositeUniqueIndexes()
    {
        // 1. Worker UQ_Worker_Orchard_Phone
        var workerType = _model.FindEntityType(typeof(Worker))!;
        var workerIndex = workerType.GetIndexes()
            .FirstOrDefault(i => i.GetDatabaseName() == "UQ_Worker_Orchard_Phone");
        Assert.That(workerIndex, Is.Not.Null);
        Assert.That(workerIndex!.IsUnique, Is.True);

        // 2. CareTasks IX_CareTasks_InvitationTokenHash
        var taskType = _model.FindEntityType(typeof(CareTask))!;
        var taskIndex = taskType.GetIndexes()
            .FirstOrDefault(i => i.GetDatabaseName() == "IX_CareTasks_InvitationTokenHash");
        Assert.That(taskIndex, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(taskIndex!.IsUnique, Is.True);
            Assert.That(taskIndex.GetFilter(), Is.EqualTo("[InvitationTokenHash] IS NOT NULL"));
        });

        // 3. Findings IX_Findings_Unresolved
        var findingType = _model.FindEntityType(typeof(Finding))!;
        var findingIndex = findingType.GetIndexes()
            .FirstOrDefault(i => i.GetDatabaseName() == "IX_Findings_Unresolved");
        Assert.That(findingIndex, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(findingIndex!.IsUnique, Is.False);
            Assert.That(findingIndex.GetFilter(), Is.EqualTo("[Status] <> 'Resolved'"));
        });

        // 4. CareTaskPlants UQ_CareTaskPlant
        var plantJoinType = _model.FindEntityType(typeof(CareTaskPlant))!;
        var plantJoinIndex = plantJoinType.GetIndexes()
            .FirstOrDefault(i => i.GetDatabaseName() == "UQ_CareTaskPlant");
        Assert.That(plantJoinIndex, Is.Not.Null);
        Assert.That(plantJoinIndex!.IsUnique, Is.True);

        // 5. CareTaskWorkers UQ_CareTaskWorker
        var workerJoinType = _model.FindEntityType(typeof(CareTaskWorker))!;
        var workerJoinIndex = workerJoinType.GetIndexes()
            .FirstOrDefault(i => i.GetDatabaseName() == "UQ_CareTaskWorker");
        Assert.That(workerJoinIndex, Is.Not.Null);
        Assert.That(workerJoinIndex!.IsUnique, Is.True);

        // 6. TaskResources UQ_TaskResource_Task_Item
        var resourceType = _model.FindEntityType(typeof(TaskResource))!;
        var resourceIndex = resourceType.GetIndexes()
            .FirstOrDefault(i => i.GetDatabaseName() == "UQ_TaskResource_Task_Item");
        Assert.That(resourceIndex, Is.Not.Null);
        Assert.That(resourceIndex!.IsUnique, Is.True);
    }

    [Test]
    public void ModelMetadata_VerifyBatch1To5ForeignKeyCounts_MustMatchExact68Rules()
    {
        Type[] batch6EntityTypes =
        [
            typeof(HarvestGrade),
            typeof(HarvestRecord),
            typeof(HarvestGradeQuantity),
            typeof(RevenueTransaction),
            typeof(SeasonProductionSummary),
            typeof(SeasonProductionSummaryGrades),
            typeof(InputCampaign),
            typeof(CampaignItem),
            typeof(InputDemand),
            typeof(SupplierDelivery),
            typeof(SupplierDeliveryLine),
            typeof(InputHandover),
            typeof(InputHandoverLine),
            typeof(OutputContract),
            typeof(ContractItem),
            typeof(OrchardSupplyRequest),
            typeof(SupplyRequestItem),
            typeof(OutputCommitment),
            typeof(ContractAllocation),
            typeof(SupplementaryRequest),
            typeof(DeliveryLot)
        ];

        var allForeignKeys = _model.GetEntityTypes()
            .Where(e => !batch6EntityTypes.Contains(e.ClrType))
            .SelectMany(e => e.GetForeignKeys())
            .Where(fk => !SecurityOperationForeignKeyScope.IsG6Relationship(fk)
                && !Fe02ForeignKeyScope.IsFe02Relationship(fk)
                && !WorkerPortalForeignKeyScope.IsWorkerPortalSecurityRelationship(fk)
                && !OrchardLayoutVersionForeignKeyScope.IsOrchardLayoutVersionRelationship(fk)
                && !CooperativeProtocolForeignKeyScope.IsCooperativeProtocolRelationship(fk)
                && !PhiEvidenceForeignKeyScope.IsReleaseRelationship(fk)
                && !Fe05PurchasePackageForeignKeyScope.IsPurchasePackageRelationship(fk)
                && !ProductUnitForeignKeyScope.Matches(fk))
            .ToList();

        var cascadeFks = allForeignKeys.Where(fk => fk.DeleteBehavior == DeleteBehavior.Cascade).ToList();
        var setNullFks = allForeignKeys.Where(fk => fk.DeleteBehavior == DeleteBehavior.SetNull).ToList();
        var restrictFks = allForeignKeys.Where(fk => fk.DeleteBehavior == DeleteBehavior.Restrict || fk.DeleteBehavior == DeleteBehavior.ClientSetNull).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(allForeignKeys, Has.Count.EqualTo(67), "System must declare exactly 67 Foreign Keys for Batch 1-5 (excluding Cooperative VietGAP governance FKs).");
            Assert.That(cascadeFks, Has.Count.EqualTo(17), "System must declare exactly 17 CASCADE Foreign Keys for Batch 1-5 (excluding Cooperative VietGAP governance FKs).");
            Assert.That(setNullFks, Has.Count.EqualTo(9), "System must declare exactly 9 SET_NULL Foreign Keys for Batch 1-5 (excluding Cooperative VietGAP governance FKs).");
            Assert.That(restrictFks, Has.Count.EqualTo(41), "System must declare exactly 41 non-cascading (Restrict) Foreign Keys for Batch 1-5 (excluding Cooperative VietGAP governance FKs).");
        });
    }

    [Test]
    public void Batch5ForeignKeysDelta_MustMatchExact30Rules()
    {
        Type[] batch5EntityTypes =
        [
            typeof(Worker),
            typeof(CareTask),
            typeof(CareTaskPlant),
            typeof(CareTaskWorker),
            typeof(TaskResource),
            typeof(ProgressUpdate),
            typeof(InspectionResult),
            typeof(Finding),
            typeof(FindingObservation)
        ];

        var batch5Fks = _model.GetEntityTypes()
            .Where(e => batch5EntityTypes.Contains(e.ClrType))
            .SelectMany(e => e.GetForeignKeys())
            .ToList();

        // Plus OperationalExpense FK to CareTask
        var expenseCareTaskFk = _model.FindEntityType(typeof(OperationalExpense))!
            .GetForeignKeys()
            .First(fk => fk.PrincipalEntityType.ClrType == typeof(CareTask));

        var expectedCareFk = batch5Fks.First(fk =>
            fk.DeclaringEntityType.ClrType == typeof(CareTask) &&
            fk.Properties.Any(p => p.Name == nameof(CareTask.ExpectedCareId)));

        var allDeltaFks = batch5Fks.Append(expenseCareTaskFk).ToList();

        var cascadeFks = allDeltaFks.Where(fk => fk.DeleteBehavior == DeleteBehavior.Cascade).ToList();
        var setNullFks = allDeltaFks.Where(fk => fk.DeleteBehavior == DeleteBehavior.SetNull).ToList();
        var restrictFks = allDeltaFks.Where(fk => fk.DeleteBehavior == DeleteBehavior.Restrict || fk.DeleteBehavior == DeleteBehavior.ClientSetNull).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(allDeltaFks, Has.Count.EqualTo(30), "Batch 5 delta must declare exactly 30 Foreign Keys.");
            Assert.That(cascadeFks, Has.Count.EqualTo(5), "Batch 5 delta must declare exactly 5 CASCADE Foreign Keys.");
            Assert.That(setNullFks, Has.Count.EqualTo(5), "Batch 5 delta must declare exactly 5 SET_NULL Foreign Keys.");
            Assert.That(restrictFks, Has.Count.EqualTo(20), "Batch 5 delta must declare exactly 20 Restrict Foreign Keys.");
            Assert.That(expenseCareTaskFk.DeleteBehavior, Is.EqualTo(DeleteBehavior.SetNull), "OperationalExpense FK to CareTask must be ON DELETE SET NULL.");
            Assert.That(expectedCareFk.IsRequired, Is.False, "CareTask FK to ExpectedCare must be nullable.");
            Assert.That(expectedCareFk.DeleteBehavior, Is.EqualTo(DeleteBehavior.Restrict), "CareTask FK to ExpectedCare must be ON DELETE RESTRICT (NO ACTION).");
        });
    }

    [Test]
    public void TaskResourcesAndCareTasks_ShouldDeclareDecimalPrecisionsMatchingADR019()
    {
        var taskType = _model.FindEntityType(typeof(CareTask))!;
        var resourceType = _model.FindEntityType(typeof(TaskResource))!;

        Assert.Multiple(() =>
        {
            // TotalLaborCost is VND currency -> (18,2)
            AssertDecimalPrecision(taskType, nameof(CareTask.TotalLaborCost), 18, 2);

            // TaskResource quantities and cost basis -> (18,4)
            AssertDecimalPrecision(resourceType, nameof(TaskResource.PlannedQuantity), 18, 4);
            AssertDecimalPrecision(resourceType, nameof(TaskResource.ReservedQuantity), 18, 4);
            AssertDecimalPrecision(resourceType, nameof(TaskResource.ActualQuantityUsed), 18, 4);
            AssertDecimalPrecision(resourceType, nameof(TaskResource.ReturnedQuantity), 18, 4);
            AssertDecimalPrecision(resourceType, nameof(TaskResource.DamagedQuantity), 18, 4);
            AssertDecimalPrecision(resourceType, nameof(TaskResource.LostQuantity), 18, 4);
            AssertDecimalPrecision(resourceType, nameof(TaskResource.CostBasisAtPosting), 18, 4);
        });
    }

    [Test]
    public void ProgressUpdate_Id_MustBeConfiguredAsValueGeneratedNever()
    {
        var entityType = _model.FindEntityType(typeof(ProgressUpdate));
        Assert.That(entityType, Is.Not.Null, "ProgressUpdate must be registered in model.");

        var idProp = entityType!.FindProperty(nameof(ProgressUpdate.Id));
        Assert.That(idProp, Is.Not.Null, "ProgressUpdate.Id property must exist in model.");
        Assert.That(idProp!.ValueGenerated, Is.EqualTo(ValueGenerated.Never),
            "ProgressUpdate.Id must be configured as ValueGenerated.Never because ID is generated by Domain factory (ProgressUpdate.Create).");
    }

    private static void AssertDecimalPrecision(IEntityType entity, string propertyName, int expectedPrecision, int expectedScale)
    {
        var prop = entity.FindProperty(propertyName);
        Assert.That(prop, Is.Not.Null, $"Property '{propertyName}' must exist on entity '{entity.ClrType.Name}'.");
        Assert.That(prop!.GetPrecision(), Is.EqualTo(expectedPrecision),
            $"Property '{propertyName}' on '{entity.ClrType.Name}' must have precision {expectedPrecision}.");
        Assert.That(prop.GetScale(), Is.EqualTo(expectedScale),
            $"Property '{propertyName}' on '{entity.ClrType.Name}' must have scale {expectedScale}.");
    }
}
