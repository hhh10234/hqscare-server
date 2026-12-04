using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Repositories;

[TestFixture]
public sealed class NameKeyExpandBaselineTests
{
    [Test]
    [Explicit("Run directly before scaffolding the name-key Expand migration.")]
    public void Model_WhenComparedBeforeExpand_HasNoPendingRelationalOperations()
    {
        using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(sql => sql.UseNetTopologySuite())
            .Options);
        var migrations = context.GetService<IMigrationsAssembly>();
        var snapshot = context.GetService<IModelRuntimeInitializer>().Initialize(
            migrations.ModelSnapshot!.Model, designTime: true);
        var actual = context.GetService<IDesignTimeModel>().Model;
        var differences = context.GetService<IMigrationsModelDiffer>().GetDifferences(
            snapshot.GetRelationalModel(), actual.GetRelationalModel());

        TestContext.Progress.WriteLine($"LATEST_MIGRATION={migrations.Migrations.Keys.Last()}");
        foreach (var operation in differences)
        {
            var target = operation switch
            {
                ColumnOperation column => $"{column.Table}.{column.Name}: {column.ColumnType}",
                DropColumnOperation drop => $"{drop.Table}.{drop.Name}",
                CreateIndexOperation index => $"{index.Table}.{index.Name}",
                DropIndexOperation drop => $"{drop.Table}.{drop.Name}",
                TableOperation table => table.Name,
                _ => "(inspect before scaffolding)",
            };
            TestContext.Progress.WriteLine($"PENDING_OPERATION={operation.GetType().Name}: {target}");
        }

        Assert.That(differences, Is.Empty, "Do not scaffold Expand over unrelated model drift.");
    }
}
