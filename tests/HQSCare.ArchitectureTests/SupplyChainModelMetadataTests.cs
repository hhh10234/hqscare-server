using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class SupplyChainModelMetadataTests
{
    private IModel _model = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=localhost;Database=Dummy;Trusted_Connection=True;",
                b => b.UseNetTopologySuite())
            .Options;

        using var context = new ApplicationDbContext(options);
        _model = context.Model;
    }

    [Test]
    public void DeliveryInformation_IsRequiredBoundedAndHasNoDefault()
    {
        var property = _model.FindEntityType(typeof(DeliveryLot))!.FindProperty(nameof(DeliveryLot.DeliveryInformation));
        Assert.That(property, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(property!.IsNullable, Is.False);
            Assert.That(property.GetColumnType(), Is.EqualTo("nvarchar(1000)"));
            Assert.That(property.GetMaxLength(), Is.EqualTo(1000));
            Assert.That(property.FindAnnotation(RelationalAnnotationNames.DefaultValue), Is.Null);
            Assert.That(property.GetDefaultValueSql(), Is.Null);
        });
    }

    [Test]
    public void SupplementaryResponseInformation_IsRequiredBoundedAndHasNoDefault()
    {
        var property = _model.FindEntityType(typeof(SupplementaryRequest))!
            .FindProperty(nameof(SupplementaryRequest.ResponseInformation));

        Assert.That(property, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(property!.IsNullable, Is.False);
            Assert.That(property.GetMaxLength(), Is.EqualTo(500));
            Assert.That(property.GetColumnType(), Is.EqualTo("nvarchar(500)"));
            Assert.That(property.FindAnnotation(RelationalAnnotationNames.DefaultValue), Is.Null);
            Assert.That(property.GetDefaultValueSql(), Is.Null);
        });
    }

    [Test]
    public void ModelMetadata_Batch7Entities_MustHaveValueGeneratedNeverOnPrimaryKey()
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

        Assert.Multiple(() =>
        {
            foreach (var type in batch7EntityTypes)
            {
                var entityType = _model.FindEntityType(type);
                Assert.That(entityType, Is.Not.Null, $"Entity type '{type.Name}' must be present in EF model.");
                var idProp = entityType!.FindProperty("Id");
                Assert.That(idProp, Is.Not.Null);
                Assert.That(idProp!.ValueGenerated, Is.EqualTo(ValueGenerated.Never),
                    $"Entity '{type.Name}' Id property must have ValueGenerated.Never configured.");
            }
        });
    }

    [Test]
    public void ModelMetadata_VerifySystemWideForeignKeyCounts_AfterBatch7_MustMatchExact114Rules()
    {
        var allForeignKeys = _model.GetEntityTypes()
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
        var noActionFks = allForeignKeys.Where(fk => fk.DeleteBehavior == DeleteBehavior.NoAction).ToList();

        Assert.Multiple(() =>
        {
            Assert.That(allForeignKeys, Has.Count.EqualTo(114), "System must declare exactly 114 Foreign Keys (excluding Cooperative VietGAP governance FKs).");
            Assert.That(cascadeFks, Has.Count.EqualTo(26), "System must declare exactly 26 CASCADE Foreign Keys after Batch 7 (excluding Cooperative VietGAP governance FKs).");
            Assert.That(setNullFks, Has.Count.EqualTo(10), "System must declare exactly 10 SET_NULL Foreign Keys after Batch 7 (excluding Cooperative VietGAP governance FKs).");
            Assert.That(restrictFks, Has.Count.EqualTo(77), "System must declare exactly 77 non-cascading (Restrict) Foreign Keys (excluding Cooperative VietGAP governance FKs).");
            Assert.That(noActionFks, Has.Count.EqualTo(1), "System must declare exactly 1 NoAction Foreign Key (InputDemands.InputCampaignId to break cycle).");

            // Verify specific Batch 7 FK behaviors
            var demandToCampaignFk = _model.FindEntityType(typeof(InputDemand))!
                .GetForeignKeys()
                .FirstOrDefault(fk => fk.PrincipalEntityType.ClrType == typeof(InputCampaign));
            Assert.That(demandToCampaignFk, Is.Not.Null);
            Assert.That(demandToCampaignFk!.DeleteBehavior, Is.EqualTo(DeleteBehavior.NoAction),
                "InputDemand -> InputCampaign must be DeleteBehavior.NoAction to prevent cascade cycle.");

            var deliveryLotToHarvestFk = _model.FindEntityType(typeof(DeliveryLot))!
                .GetForeignKeys()
                .FirstOrDefault(fk => fk.PrincipalEntityType.ClrType == typeof(HarvestRecord));
            Assert.That(deliveryLotToHarvestFk, Is.Not.Null);
            Assert.That(deliveryLotToHarvestFk!.DeleteBehavior, Is.EqualTo(DeleteBehavior.SetNull),
                "DeliveryLot -> HarvestRecord must be DeleteBehavior.SetNull.");
        });
    }
}
