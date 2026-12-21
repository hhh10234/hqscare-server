using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class HarvestModelMetadataTests
{
    private static readonly string[] _expectedGradeUniqueProps = ["MemberOrchardId", "VarietyId", "GradeName"];
    private static readonly string[] _expectedRecordGradeUniqueProps = ["HarvestRecordId", "HarvestGradeId"];
    private static readonly string[] _expectedSeasonSummaryUniqueProps = ["CropSeasonId"];
    private static readonly string[] _expectedSummaryGradeUniqueProps = ["SeasonProductionSummaryId", "HarvestGradeId"];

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
    public void Batch6Entities_MustBeRegisteredInModel()
    {
        Type[] batch6EntityTypes =
        [
            typeof(HarvestGrade),
            typeof(HarvestRecord),
            typeof(HarvestGradeQuantity),
            typeof(RevenueTransaction),
            typeof(SeasonProductionSummary),
            typeof(SeasonProductionSummaryGrades)
        ];

        Assert.Multiple(() =>
        {
            foreach (var type in batch6EntityTypes)
            {
                var entityType = _model.FindEntityType(type);
                Assert.That(entityType, Is.Not.Null, $"Entity type '{type.Name}' must be registered in DbContext model.");
            }
        });
    }

    [Test]
    public void Batch6Entities_MustDeclareExpectedCheckConstraints()
    {
        Type[] batch6EntityTypes =
        [
            typeof(HarvestGrade),
            typeof(HarvestRecord),
            typeof(HarvestGradeQuantity),
            typeof(RevenueTransaction),
            typeof(SeasonProductionSummary),
            typeof(SeasonProductionSummaryGrades)
        ];

        var declaredCheckConstraintNames = batch6EntityTypes
            .Select(_model.FindEntityType)
            .Where(e => e != null)
            .SelectMany(e => e!.GetCheckConstraints())
            .Select(c => c.Name)
            .ToList();

        string[] expectedCheckConstraintNames =
        [
            "CHK_HarvestGrades_Status",
            "CHK_HarvestGrades_GradeOrder",
            "CHK_HarvestRecords_EnteredQuantity",
            "CHK_HarvestRecords_TotalHarvestedQuantity",
            "CHK_HarvestRecords_EstimatedDiscardedQuantity",
            "CHK_HarvestGradeQuantities_Quantity",
            "CHK_RevenueTransactions_Source",
            "CHK_RevenueTransactions_Amount",
            "CHK_RevenueTransactions_Quantity",
            "CHK_RevenueTransactions_UnitPrice",
            "CHK_SeasonProductionSummaries_TotalYield",
            "CHK_SeasonProductionSummaryGrades_Quantity"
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
    public void Batch6Entities_MustDeclareUniqueAndForeignKeyIndexes()
    {
        // 1. HarvestGrades UQ_HarvestGrades_Orchard_Variety_Name
        var gradeType = _model.FindEntityType(typeof(HarvestGrade))!;
        var gradeUniqueIndex = gradeType.GetIndexes().FirstOrDefault(i => i.GetDatabaseName() == "UQ_HarvestGrades_Orchard_Variety_Name");
        Assert.That(gradeUniqueIndex, Is.Not.Null);
        Assert.That(gradeUniqueIndex!.IsUnique, Is.True);
        Assert.That(gradeUniqueIndex.Properties.Select(p => p.Name).ToArray(),
            Is.EqualTo(_expectedGradeUniqueProps),
            "UQ_HarvestGrades_Orchard_Variety_Name must cover (MemberOrchardId, VarietyId, GradeName) in exact order.");

        // 2. HarvestGradeQuantities UQ_HarvestGradeQuantities_Record_Grade
        var gradeQtyType = _model.FindEntityType(typeof(HarvestGradeQuantity))!;
        var recordGradeUniqueIndex = gradeQtyType.GetIndexes().FirstOrDefault(i => i.GetDatabaseName() == "UQ_HarvestGradeQuantities_Record_Grade");
        Assert.That(recordGradeUniqueIndex, Is.Not.Null);
        Assert.That(recordGradeUniqueIndex!.IsUnique, Is.True);
        Assert.That(recordGradeUniqueIndex.Properties.Select(p => p.Name).ToArray(),
            Is.EqualTo(_expectedRecordGradeUniqueProps),
            "UQ_HarvestGradeQuantities_Record_Grade must cover (HarvestRecordId, HarvestGradeId) in exact order.");

        // 3. SeasonProductionSummaries UQ_SeasonProductionSummaries_CropSeason
        var summaryType = _model.FindEntityType(typeof(SeasonProductionSummary))!;
        var seasonSummaryIndex = summaryType.GetIndexes().FirstOrDefault(i => i.GetDatabaseName() == "UQ_SeasonProductionSummaries_CropSeason");
        Assert.That(seasonSummaryIndex, Is.Not.Null);
        Assert.That(seasonSummaryIndex!.IsUnique, Is.True);
        Assert.That(seasonSummaryIndex.Properties.Select(p => p.Name).ToArray(),
            Is.EqualTo(_expectedSeasonSummaryUniqueProps),
            "UQ_SeasonProductionSummaries_CropSeason must cover (CropSeasonId).");

        // 4. SeasonProductionSummaryGrades UQ_SeasonProductionSummaryGrades_Summary_Grade
        var summaryGradesType = _model.FindEntityType(typeof(SeasonProductionSummaryGrades))!;
        var summaryGradeIndex = summaryGradesType.GetIndexes().FirstOrDefault(i => i.GetDatabaseName() == "UQ_SeasonProductionSummaryGrades_Summary_Grade");
        Assert.That(summaryGradeIndex, Is.Not.Null);
        Assert.That(summaryGradeIndex!.IsUnique, Is.True);
        Assert.That(summaryGradeIndex.Properties.Select(p => p.Name).ToArray(),
            Is.EqualTo(_expectedSummaryGradeUniqueProps),
            "UQ_SeasonProductionSummaryGrades_Summary_Grade must cover (SeasonProductionSummaryId, HarvestGradeId) in exact order.");

        // 5. Verify that all 14 Batch 6 Foreign Keys have a leading index
        Type[] batch6EntityTypes =
        [
            typeof(HarvestGrade),
            typeof(HarvestRecord),
            typeof(HarvestGradeQuantity),
            typeof(RevenueTransaction),
            typeof(SeasonProductionSummary),
            typeof(SeasonProductionSummaryGrades)
        ];

        var batch6Fks = batch6EntityTypes
            .Select(t => _model.FindEntityType(t)!)
            .SelectMany(e => e.GetForeignKeys())
            .ToList();

        Assert.That(batch6Fks, Has.Count.EqualTo(14), "Batch 6 must declare exactly 14 Foreign Keys.");

        foreach (var fk in batch6Fks)
        {
            var firstFkProp = fk.Properties[0];
            var entityIndexes = fk.DeclaringEntityType.GetIndexes();
            var hasLeadingIndex = entityIndexes.Any(idx => idx.Properties[0] == firstFkProp);
            Assert.That(hasLeadingIndex, Is.True,
                $"Foreign Key '{fk.DeclaringEntityType.ClrType.Name}.{firstFkProp.Name}' must have a leading index covering it.");
        }
    }

    [Test]
    public void Batch6Entities_MustUseValueGeneratedNeverOnPrimaryKeyGuid()
    {
        Type[] batch6EntityTypes =
        [
            typeof(HarvestGrade),
            typeof(HarvestRecord),
            typeof(HarvestGradeQuantity),
            typeof(RevenueTransaction),
            typeof(SeasonProductionSummary),
            typeof(SeasonProductionSummaryGrades)
        ];

        Assert.Multiple(() =>
        {
            foreach (var type in batch6EntityTypes)
            {
                var entityType = _model.FindEntityType(type);
                Assert.That(entityType, Is.Not.Null);
                var idProp = entityType!.FindProperty("Id");
                Assert.That(idProp, Is.Not.Null);
                Assert.That(idProp!.ValueGenerated, Is.EqualTo(ValueGenerated.Never),
                    $"Entity '{type.Name}' Id property must have ValueGenerated.Never configured.");
            }
        });
    }

    [Test]
    public void ModelMetadata_VerifySystemWideForeignKeyCounts_MustMatchExact82Rules()
    {
        Type[] batch7EntityTypes =
        [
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
            .Where(e => !batch7EntityTypes.Contains(e.ClrType))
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
            Assert.That(allForeignKeys, Has.Count.EqualTo(81), "System must declare exactly 81 Foreign Keys after Batch 6 (excluding Cooperative VietGAP governance FKs).");
            Assert.That(cascadeFks, Has.Count.EqualTo(19), "System must declare exactly 19 CASCADE Foreign Keys after Batch 6 (excluding Cooperative VietGAP governance FKs).");
            Assert.That(setNullFks, Has.Count.EqualTo(9), "System must declare exactly 9 SET_NULL Foreign Keys after Batch 6 (excluding Cooperative VietGAP governance FKs).");
            Assert.That(restrictFks, Has.Count.EqualTo(53), "System must declare exactly 53 non-cascading (Restrict) Foreign Keys after Batch 6 (excluding Cooperative VietGAP governance FKs).");

            // Identity check: exact two Batch 6 cascade foreign keys must be internal child-to-parent cascades
            var hgqCascade = _model.FindEntityType(typeof(HarvestGradeQuantity))!
                .GetForeignKeys()
                .FirstOrDefault(fk => fk.PrincipalEntityType.ClrType == typeof(HarvestRecord));
            Assert.That(hgqCascade, Is.Not.Null);
            Assert.That(hgqCascade!.DeleteBehavior, Is.EqualTo(DeleteBehavior.Cascade),
                "HarvestGradeQuantity -> HarvestRecord must be DeleteBehavior.Cascade.");

            var spsgCascade = _model.FindEntityType(typeof(SeasonProductionSummaryGrades))!
                .GetForeignKeys()
                .FirstOrDefault(fk => fk.PrincipalEntityType.ClrType == typeof(SeasonProductionSummary));
            Assert.That(spsgCascade, Is.Not.Null);
            Assert.That(spsgCascade!.DeleteBehavior, Is.EqualTo(DeleteBehavior.Cascade),
                "SeasonProductionSummaryGrades -> SeasonProductionSummary must be DeleteBehavior.Cascade.");
        });
    }
}
