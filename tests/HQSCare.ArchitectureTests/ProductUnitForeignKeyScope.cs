using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

// Pin the three product-unit relationships independently of the older batch snapshots.
internal static class ProductUnitForeignKeyScope
{
    public static bool Matches(IForeignKey key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return key.DeclaringEntityType.ClrType == typeof(InputProductUnit)
            || (key.DeclaringEntityType.ClrType == typeof(CampaignItem)
                && key.Properties.Any(property => property.Name == nameof(CampaignItem.StockUnitIdSnapshot)));
    }
}

[TestFixture]
public sealed class ProductUnitForeignKeyScopeTests
{
    [Test]
    public void ProductUnits_LinksAndPublicationSnapshot_ShouldRestrictDeletion()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(x => x.UseNetTopologySuite())
            .Options;
        using var context = new ApplicationDbContext(options);
        var model = context.GetService<IDesignTimeModel>().Model;
        var keys = model.GetEntityTypes().SelectMany(type => type.GetForeignKeys())
            .Where(ProductUnitForeignKeyScope.Matches)
            .Select(key => (key.DeclaringEntityType.ClrType, key.Properties.Single().Name,
                key.PrincipalEntityType.ClrType, key.IsRequired, key.DeleteBehavior));

        (Type, string, Type, bool, DeleteBehavior)[] expected =
        [
            (typeof(InputProductUnit), nameof(InputProductUnit.InputProductId), typeof(InputProduct), true, DeleteBehavior.Restrict),
            (typeof(InputProductUnit), nameof(InputProductUnit.UnitId), typeof(Unit), true, DeleteBehavior.Restrict),
            (typeof(CampaignItem), nameof(CampaignItem.StockUnitIdSnapshot), typeof(Unit), false, DeleteBehavior.Restrict)
        ];
        Assert.That(keys, Is.EquivalentTo(expected));
    }
}
