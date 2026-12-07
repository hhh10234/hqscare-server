using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

// The batch FK-count tests pin the schema of their batch; FE-05 structured purchase package (SPEC inventory-costing §22.5)
// adds two FKs after those batches, so they are scoped out there and asserted exactly here.
internal static class Fe05PurchasePackageForeignKeyScope
{
    public static bool IsPurchasePackageRelationship(IForeignKey foreignKey)
    {
        ArgumentNullException.ThrowIfNull(foreignKey);

        if (foreignKey.Properties.Count != 1 || foreignKey.PrincipalEntityType.ClrType != typeof(Unit))
        {
            return false;
        }

        var dependent = foreignKey.DeclaringEntityType.ClrType;
        var property = foreignKey.Properties[0].Name;

        return (dependent == typeof(InventoryItem) && property == nameof(InventoryItem.PurchasePackageUnitId))
            || (dependent == typeof(InventoryMovement) && property == nameof(InventoryMovement.PackageUnitId));
    }
}

[TestFixture]
public sealed class Fe05PurchasePackageForeignKeyScopeTests
{
    [Test]
    public void PurchasePackageRelationships_BothForeignKeys_ExistOptionalIndexedAndUseRestrict()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(x => x.UseNetTopologySuite())
            .Options;

        using var dbContext = new ApplicationDbContext(options);
        var model = dbContext.GetService<IDesignTimeModel>().Model;

        var matched = model.GetEntityTypes()
            .SelectMany(e => e.GetForeignKeys())
            .Where(Fe05PurchasePackageForeignKeyScope.IsPurchasePackageRelationship)
            .ToList();

        Assert.That(matched, Has.Count.EqualTo(2), "Exactly 2 FE-05 purchase package foreign keys must be scoped.");
        foreach (var foreignKey in matched)
        {
            Assert.Multiple(() =>
            {
                Assert.That(foreignKey.DeleteBehavior, Is.EqualTo(DeleteBehavior.Restrict));
                Assert.That(foreignKey.IsRequired, Is.False);
                Assert.That(foreignKey.DeclaringEntityType.GetIndexes()
                    .Any(index => index.Properties.Take(1).SequenceEqual(foreignKey.Properties)), Is.True);
            });
        }
    }
}
