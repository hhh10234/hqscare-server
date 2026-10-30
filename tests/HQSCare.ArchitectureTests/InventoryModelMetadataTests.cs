using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class InventoryModelMetadataTests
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
    public void InventoryItemModelMetadata_ShouldDeclareRequiredCheckConstraintsAndOmitOnHandNonNegative()
    {
        var entityType = _model.FindEntityType(typeof(InventoryItem));
        Assert.That(entityType, Is.Not.Null, "InventoryItem must be registered in DbContext model.");

        var checkConstraints = entityType!.GetCheckConstraints().ToList();

        Assert.Multiple(() =>
        {
            Assert.That(checkConstraints.Any(c => c.Name == "CK_InventoryItems_ConversionFactor_Positive"), Is.True);
            Assert.That(checkConstraints.Any(c => c.Name == "CK_InventoryItems_ReservedQuantity_NonNegative"), Is.True);
            Assert.That(checkConstraints.Any(c => c.Name == "CK_InventoryItems_AvailableQuantity_NonNegative"), Is.True);
            Assert.That(checkConstraints.Any(c => c.Name == "CK_InventoryItems_DamagedQuantity_NonNegative"), Is.True);
            Assert.That(checkConstraints.Any(c => c.Name == "CK_InventoryItems_LostQuantity_NonNegative"), Is.True);
            Assert.That(checkConstraints.Any(c => c.Name == "CK_InventoryItems_RetiredQuantity_NonNegative"), Is.True);
            Assert.That(checkConstraints.Any(c => c.Name == "CK_InventoryItems_WeightedAverageCost_NonNegative"), Is.True);
            Assert.That(checkConstraints.Any(c => c.Name == "CK_InventoryItems_Status"), Is.True);
            Assert.That(checkConstraints.Any(c => c.Name == "CK_InventoryItems_ItemType"), Is.True);

            // GBR-91: Must NOT have CHECK constraint on OnHandQuantity >= 0 to allow temporary negative stock in field operations
            Assert.That(checkConstraints.Any(c => c.Name != null && c.Name.Contains("OnHand", StringComparison.OrdinalIgnoreCase)), Is.False,
                "InventoryItems must not enforce CHECK [OnHandQuantity] >= 0 (GBR-91 permits temporary negative physical stock).");
        });
    }

    [Test]
    public void InventoryItemModelMetadata_ShouldIgnoreMaterialAvailableQuantity()
    {
        var entityType = _model.FindEntityType(typeof(InventoryItem));
        Assert.That(entityType, Is.Not.Null);

        var property = entityType!.FindProperty(nameof(InventoryItem.MaterialAvailableQuantity));
        Assert.That(property, Is.Null, "MaterialAvailableQuantity must be ignored / unmapped to prevent mapping to physical table.");
    }

    [Test]
    public void InventoryItemModelMetadata_ShouldDeclareFilteredUniqueIndexOnMemberOrchardAndInputProduct()
    {
        var entityType = _model.FindEntityType(typeof(InventoryItem));
        Assert.That(entityType, Is.Not.Null);

        var index = entityType!.GetIndexes()
            .FirstOrDefault(i => i.GetDatabaseName() == "UQ_InventoryItem_Orchard_Product");

        Assert.That(index, Is.Not.Null, "UQ_InventoryItem_Orchard_Product index must exist.");
        Assert.Multiple(() =>
        {
            Assert.That(index!.IsUnique, Is.True);
            Assert.That(index.GetFilter(), Is.EqualTo("[InputProductId] IS NOT NULL"));
            var indexedPropertyNames = index.Properties.Select(p => p.Name).ToList();
            Assert.That(indexedPropertyNames, Is.EqualTo(new[] { nameof(InventoryItem.MemberOrchardId), nameof(InventoryItem.InputProductId) }),
                "UQ_InventoryItem_Orchard_Product must index MemberOrchardId and InputProductId.");
        });
    }

    [Test]
    public void InventoryAndExpensesModelMetadata_ShouldDeclareDecimalPrecisionsMatchingADR019()
    {
        var itemEntity = _model.FindEntityType(typeof(InventoryItem))!;
        var movementEntity = _model.FindEntityType(typeof(InventoryMovement))!;
        var expenseEntity = _model.FindEntityType(typeof(OperationalExpense))!;

        Assert.Multiple(() =>
        {
            // ADR-019: decimal(18,4) for inventory stock quantities, conversion factor and weighted average cost
            AssertDecimalPrecision(itemEntity, nameof(InventoryItem.ConversionFactor), 18, 4);
            AssertDecimalPrecision(itemEntity, nameof(InventoryItem.OnHandQuantity), 18, 4);
            AssertDecimalPrecision(itemEntity, nameof(InventoryItem.ReservedQuantity), 18, 4);
            AssertDecimalPrecision(itemEntity, nameof(InventoryItem.AvailableQuantity), 18, 4);
            AssertDecimalPrecision(itemEntity, nameof(InventoryItem.DamagedQuantity), 18, 4);
            AssertDecimalPrecision(itemEntity, nameof(InventoryItem.LostQuantity), 18, 4);
            AssertDecimalPrecision(itemEntity, nameof(InventoryItem.RetiredQuantity), 18, 4);
            AssertDecimalPrecision(itemEntity, nameof(InventoryItem.WeightedAverageCost), 18, 4);

            // ADR-019: decimal(18,4) for movement quantities and unit price; decimal(18,2) for amount VND
            AssertDecimalPrecision(movementEntity, nameof(InventoryMovement.Quantity), 18, 4);
            AssertDecimalPrecision(movementEntity, nameof(InventoryMovement.PackageQuantity), 18, 4);
            AssertDecimalPrecision(movementEntity, nameof(InventoryMovement.UnitPrice), 18, 4);
            AssertDecimalPrecision(movementEntity, nameof(InventoryMovement.Amount), 18, 2);

            // ADR-019: decimal(18,2) for operational expense amount VND
            AssertDecimalPrecision(expenseEntity, nameof(OperationalExpense.Amount), 18, 2);
        });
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

    [Test]
    public void InventoryMovementModelMetadata_ShouldDeclareCheckConstraintsAndRelationships()
    {
        var entityType = _model.FindEntityType(typeof(InventoryMovement));
        Assert.That(entityType, Is.Not.Null, "InventoryMovement must be registered in DbContext model.");

        var checkConstraints = entityType!.GetCheckConstraints().ToList();

        Assert.Multiple(() =>
        {
            Assert.That(checkConstraints.Any(c => c.Name == "CK_InventoryMovements_MovementType"), Is.True);
            Assert.That(checkConstraints.Any(c => c.Name == "CK_InventoryMovements_UnitPrice_NonNegative"), Is.True);
            Assert.That(checkConstraints.Any(c => c.Name == "CK_InventoryMovements_Amount_NonNegative"), Is.True);
        });

        var fk = entityType.GetForeignKeys()
            .FirstOrDefault(f => f.PrincipalEntityType.ClrType == typeof(InventoryItem));

        Assert.That(fk, Is.Not.Null);
        Assert.That(fk!.DeleteBehavior, Is.EqualTo(DeleteBehavior.Restrict));
    }

    [Test]
    public void OperationalExpenseModelMetadata_ShouldDeclareCheckConstraintAndDeferredIndexes()
    {
        var entityType = _model.FindEntityType(typeof(OperationalExpense));
        Assert.That(entityType, Is.Not.Null, "OperationalExpense must be registered in DbContext model.");

        var amountCheck = entityType!.GetCheckConstraints()
            .FirstOrDefault(c => c.Name == "CK_OperationalExpenses_Amount_NonNegative");

        Assert.That(amountCheck, Is.Not.Null);
        Assert.That(amountCheck!.Sql, Is.EqualTo("[Amount] >= 0"));

        var indexes = entityType.GetIndexes().ToList();
        Assert.Multiple(() =>
        {
            Assert.That(indexes.Any(i => i.Properties.Any(p => p.Name == nameof(OperationalExpense.RelatedCropSeasonId))), Is.True,
                "RelatedCropSeasonId must have an index for deferred FK optimization in Batch 4.");
            Assert.That(indexes.Any(i => i.Properties.Any(p => p.Name == nameof(OperationalExpense.RelatedCareTaskId))), Is.True,
                "RelatedCareTaskId must have an index for deferred FK optimization in Batch 5.");
        });

        var zoneFk = entityType.GetForeignKeys()
            .FirstOrDefault(f => f.PrincipalEntityType.ClrType == typeof(Zone));
        Assert.That(zoneFk, Is.Not.Null);
        Assert.That(zoneFk!.DeleteBehavior, Is.EqualTo(DeleteBehavior.SetNull));
    }

    [Test]
    public void InventoryMovement_Id_MustBeConfiguredAsValueGeneratedNever()
    {
        var entityType = _model.FindEntityType(typeof(InventoryMovement));
        Assert.That(entityType, Is.Not.Null, "InventoryMovement must be registered in model.");

        var idProp = entityType!.FindProperty(nameof(InventoryMovement.Id));
        Assert.That(idProp, Is.Not.Null, "InventoryMovement.Id property must exist in model.");
        Assert.That(idProp!.ValueGenerated, Is.EqualTo(ValueGenerated.Never),
            "InventoryMovement.Id must be configured as ValueGenerated.Never because ID is generated by Domain factory (InventoryMovement.Create...).");
    }
}
