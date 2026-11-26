using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class CropSeasonModelMetadataTests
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
    public void Batch4Entities_MustBeRegisteredInModel()
    {
        Type[] batch4EntityTypes =
        [
            typeof(VarietyLifecycle),
            typeof(LifecycleStage),
            typeof(SeasonalStage),
            typeof(CareAction),
            typeof(CropSeason),
            typeof(SeasonalCarePlan),
            typeof(CropSeasonStage),
            typeof(CarePlanAdjustment),
            typeof(ExpectedCare),
            typeof(StageReview)
        ];

        Assert.Multiple(() =>
        {
            foreach (var type in batch4EntityTypes)
            {
                var entityType = _model.FindEntityType(type);
                Assert.That(entityType, Is.Not.Null, $"Entity type '{type.Name}' must be registered in DbContext model.");
            }
        });
    }

    [Test]
    public void Batch4Entities_MustDeclareExact16CheckConstraints()
    {
        Type[] batch4EntityTypes =
        [
            typeof(VarietyLifecycle),
            typeof(LifecycleStage),
            typeof(SeasonalStage),
            typeof(CareAction),
            typeof(CropSeason),
            typeof(SeasonalCarePlan),
            typeof(CropSeasonStage),
            typeof(CarePlanAdjustment),
            typeof(ExpectedCare),
            typeof(StageReview)
        ];

        var declaredCheckConstraintNames = batch4EntityTypes
            .Select(_model.FindEntityType)
            .Where(e => e != null)
            .SelectMany(e => e!.GetCheckConstraints())
            .Select(c => c.Name)
            .ToList();

        string[] expectedCheckConstraintNames =
        [
            "CK_VarietyLifecycles_Version",
            "CK_LifecycleStages_StageOrder",
            "CK_SeasonalStages_StageOrder",
            "CK_CareActions_Recurrence",
            "CK_CareActions_RecurrenceRule",
            "CK_CareActions_DefaultQuantity",
            "CK_CropSeasons_Status",
            "CK_CropSeasons_Dates",
            "CK_SeasonalCarePlans_Version",
            "CK_CropSeasonStages_Status",
            "CK_CropSeasonStages_StageOrder",
            "CK_CropSeasonStages_Dates",
            "CK_CarePlanAdjustments_Reason",
            "CK_StageReviews_Decision",
            "CK_StageReviews_Observations",
            "CK_StageReviews_KeepRule"
        ];

        Assert.Multiple(() =>
        {
            Assert.That(declaredCheckConstraintNames, Has.Count.EqualTo(16), "Batch 4 entities must declare exactly 16 CHECK constraints.");
            foreach (var expectedName in expectedCheckConstraintNames)
            {
                Assert.That(declaredCheckConstraintNames, Contains.Item(expectedName), $"CHECK constraint '{expectedName}' must be declared.");
            }
        });
    }

    [Test]
    public void Batch4Entities_MustDeclareFilteredUniqueIndexes()
    {
        var lifecycleType = _model.FindEntityType(typeof(VarietyLifecycle));
        Assert.That(lifecycleType, Is.Not.Null);
        var currentLifecycleIndex = lifecycleType!.GetIndexes()
            .FirstOrDefault(i => i.GetDatabaseName() == "UQ_Current_VarietyLifecycle_Orchard_Variety");
        Assert.That(currentLifecycleIndex, Is.Not.Null);
        Assert.That(currentLifecycleIndex!.IsUnique, Is.True);
        Assert.That(currentLifecycleIndex.GetFilter(), Is.EqualTo("[IsCurrent] = 1"));

        var cropSeasonType = _model.FindEntityType(typeof(CropSeason));
        Assert.That(cropSeasonType, Is.Not.Null);
        var activeSeasonIndex = cropSeasonType!.GetIndexes()
            .FirstOrDefault(i => i.GetDatabaseName() == "UQ_ActiveCropSeason_Zone_Variety");
        Assert.That(activeSeasonIndex, Is.Not.Null);
        Assert.That(activeSeasonIndex!.IsUnique, Is.True);
        Assert.That(activeSeasonIndex.GetFilter(), Is.EqualTo("[Status] = 'Active'"));

        var seasonStageType = _model.FindEntityType(typeof(CropSeasonStage));
        Assert.That(seasonStageType, Is.Not.Null);
        var activeStageIndex = seasonStageType!.GetIndexes()
            .FirstOrDefault(i => i.GetDatabaseName() == "UQ_ActiveStage_Per_Season");
        Assert.That(activeStageIndex, Is.Not.Null);
        Assert.That(activeStageIndex!.IsUnique, Is.True);
        Assert.That(activeStageIndex.GetFilter(), Is.EqualTo("[Status] = 'Active'"));

        var stageOrderIndex = seasonStageType.GetIndexes()
            .FirstOrDefault(i => i.GetDatabaseName() == "IX_CropSeasonStages_CropSeasonId_StageOrder");
        Assert.That(stageOrderIndex, Is.Not.Null);
        Assert.That(stageOrderIndex!.IsUnique, Is.True, "Composite index (CropSeasonId, StageOrder) must be unique.");
    }

    [Test]
    public void ModelMetadata_VerifyBatch1To4ForeignKeyCounts_MustMatchExact38Rules()
    {
        Type[] laterBatchEntityTypes =
        [
            typeof(Worker),
            typeof(CareTask),
            typeof(CareTaskPlant),
            typeof(CareTaskWorker),
            typeof(TaskResource),
            typeof(ProgressUpdate),
            typeof(InspectionResult),
            typeof(Finding),
            typeof(FindingObservation),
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
            .Where(e => !laterBatchEntityTypes.Contains(e.ClrType))
            .SelectMany(e => e.GetForeignKeys())
            .Where(fk => fk.PrincipalEntityType.ClrType != typeof(CareTask))
            .Where(fk => !SecurityOperationForeignKeyScope.IsG6Relationship(fk) && !Fe02ForeignKeyScope.IsFe02Relationship(fk))
            .ToList();

        var cascadeFks = allForeignKeys.Where(fk => fk.DeleteBehavior == DeleteBehavior.Cascade).ToList();
        var setNullFks = allForeignKeys.Where(fk => fk.DeleteBehavior == DeleteBehavior.SetNull).ToList();
        var restrictFks = allForeignKeys.Where(fk => fk.DeleteBehavior == DeleteBehavior.Restrict || fk.DeleteBehavior == DeleteBehavior.ClientSetNull).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(allForeignKeys, Has.Count.EqualTo(38), "Batch 1-4 entities must declare exactly 38 Foreign Keys.");
            Assert.That(cascadeFks, Has.Count.EqualTo(12), "Batch 1-4 entities must declare exactly 12 CASCADE Foreign Keys.");
            Assert.That(setNullFks, Has.Count.EqualTo(5), "Batch 1-4 entities must declare exactly 5 SET_NULL Foreign Keys.");
            Assert.That(restrictFks, Has.Count.EqualTo(21), "Batch 1-4 entities must declare exactly 21 non-cascading (Restrict) Foreign Keys.");
        });
    }

    [Test]
    public void OperationalExpenses_MustHaveSetNullForeignKeyToCropSeasons()
    {
        var expenseType = _model.FindEntityType(typeof(OperationalExpense));
        Assert.That(expenseType, Is.Not.Null);

        var cropSeasonFk = expenseType!.GetForeignKeys()
            .FirstOrDefault(fk => fk.PrincipalEntityType.ClrType == typeof(CropSeason));

        Assert.That(cropSeasonFk, Is.Not.Null, "OperationalExpense must have foreign key relationship to CropSeason.");
        Assert.That(cropSeasonFk!.DeleteBehavior, Is.EqualTo(DeleteBehavior.SetNull), "CropSeason FK must be ON DELETE SET NULL.");
    }
}
