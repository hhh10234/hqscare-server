using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

internal static class PhiEvidenceForeignKeyScope
{
    internal static bool IsReleaseRelationship(IForeignKey foreignKey) =>
        foreignKey.DeclaringEntityType.ClrType == typeof(PhiEvidenceDocument)
        || foreignKey.DeclaringEntityType.ClrType == typeof(PhiEvidenceRevision)
        || foreignKey.DeclaringEntityType.ClrType == typeof(VerifiedCareOccurrence);
}

[TestFixture]
public sealed class PhiEvidenceForeignKeyScopeTests
{
    [Test]
    public void EvidenceAndOccurrenceRelationships_AllTwelveForeignKeys_RestrictDeletes()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlServer(sql => sql.UseNetTopologySuite()).Options;
        using var context = new ApplicationDbContext(options);
        var model = context.GetService<IDesignTimeModel>().Model;
        var foreignKeys = model.GetEntityTypes()
            .SelectMany(entity => entity.GetForeignKeys())
            .Where(PhiEvidenceForeignKeyScope.IsReleaseRelationship).ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(foreignKeys, Has.Length.EqualTo(12));
            Assert.That(foreignKeys.Select(foreignKey => foreignKey.DeleteBehavior), Is.All.EqualTo(DeleteBehavior.Restrict));
        });
    }
}
