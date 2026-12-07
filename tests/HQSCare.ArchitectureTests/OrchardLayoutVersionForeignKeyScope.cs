using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

internal static class OrchardLayoutVersionForeignKeyScope
{
    public static bool IsOrchardLayoutVersionRelationship(IForeignKey foreignKey)
    {
        ArgumentNullException.ThrowIfNull(foreignKey);

        if (foreignKey.Properties.Count != 1)
        {
            return false;
        }

        var dependent = foreignKey.DeclaringEntityType.ClrType;
        var principal = foreignKey.PrincipalEntityType.ClrType;
        var property = foreignKey.Properties[0].Name;

        return dependent == typeof(OrchardLayoutVersion)
            && ((principal == typeof(MemberOrchard) && property == nameof(OrchardLayoutVersion.MemberOrchardId))
                || (principal == typeof(CropSeason) && property == nameof(OrchardLayoutVersion.CropSeasonId))
                || (principal == typeof(User) && property == nameof(OrchardLayoutVersion.CapturedByUserId)));
    }
}

[TestFixture]
public sealed class OrchardLayoutVersionForeignKeyScopeTests
{
    [Test]
    public void OrchardLayoutVersionRelationships_AllThreeForeignKeys_ExistAndUseRestrict()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(x => x.UseNetTopologySuite())
            .Options;

        using var dbContext = new ApplicationDbContext(options);
        var model = dbContext.GetService<IDesignTimeModel>().Model;

        var matched = model.GetEntityTypes()
            .SelectMany(e => e.GetForeignKeys())
            .Where(OrchardLayoutVersionForeignKeyScope.IsOrchardLayoutVersionRelationship)
            .ToList();

        Assert.Multiple(() =>
        {
            Assert.That(matched, Has.Count.EqualTo(3),
                "Exactly 3 OrchardLayoutVersion foreign keys must be scoped.");
            Assert.That(matched.All(fk => fk.DeleteBehavior == DeleteBehavior.Restrict), Is.True,
                "All 3 OrchardLayoutVersion foreign keys must use DeleteBehavior.Restrict.");
        });
    }
}
