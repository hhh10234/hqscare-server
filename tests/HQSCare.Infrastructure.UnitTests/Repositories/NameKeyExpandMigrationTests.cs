#if !NAME_KEY_DROP
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Repositories;

[TestFixture]
public sealed class NameKeyExpandMigrationTests
{
    private const string Baseline = "20261203040419_AddInputCampaignRegistrationDetails";
    private const string Column = "NormalizedNameKey";
    private const string StoreType = "varbinary(1683)";
    private static readonly string[] Tables = ["MemberOrchards", "Zones", "PlantingRows", "FruitTypes", "Varieties"];

    [Test]
    public void Model_AtExpand_ContainsOnlyTheFiveNullableShadowKeys()
    {
        using var context = CreateContext();
        var model = context.GetService<IDesignTimeModel>().Model;
        var entities = model.GetEntityTypes().Where(entity => entity.FindProperty(Column) is not null).ToArray();
        Assert.That(entities.Select(entity => entity.GetTableName()), Is.EquivalentTo(Tables));

        Assert.Multiple(() =>
        {
            foreach (var entity in entities)
            {
                var property = entity.FindProperty(Column)!;
                Assert.That(property.IsShadowProperty(), Is.True, entity.Name);
                Assert.That(property.IsNullable, Is.True, entity.Name);
                Assert.That(property.GetColumnType(), Is.EqualTo(StoreType), entity.Name);
                Assert.That(entity.GetIndexes().Any(index => index.Properties.Contains(property)), Is.False, entity.Name);
            }

            var nameIndex = model.GetRelationalModel().Tables.Single(table => table.Name == "FruitTypes")
                .Indexes.Single(index => index.Name == "IX_FruitTypes_Name");
            Assert.That(nameIndex.IsUnique, Is.True);
        });
    }

    [Test]
    public void Migrations_AtExpand_OnlyAddTheFiveColumnsAndMatchTheModel()
    {
        using var context = CreateContext();
        var migrations = context.GetService<IMigrationsAssembly>();
        var migrationIds = migrations.Migrations.Keys.ToArray();
        // Feature migrations may follow Expand; Expand itself must still directly follow its baseline.
        var expandIndex = Array.FindIndex(migrationIds, id => id.EndsWith("_ExpandNormalizedNameKeys", StringComparison.Ordinal));
        Assert.That(expandIndex, Is.GreaterThan(0), "Expand must exist after its baseline.");
        Assert.That(migrationIds[expandIndex - 1], Is.EqualTo(Baseline), "Expand must stand alone right after its baseline.");
        var provider = context.Database.ProviderName!;
        var expand = migrations.CreateMigration(migrations.Migrations[migrationIds[expandIndex]], provider);
        var model = context.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        var initializer = context.GetService<IModelRuntimeInitializer>();
        var differ = context.GetService<IMigrationsModelDiffer>();

        AssertAddsOnlyKeys(expand.UpOperations);
        Assert.That(expand.DownOperations, Has.Count.EqualTo(Tables.Length));
        Assert.That(expand.DownOperations, Is.All.TypeOf<DropColumnOperation>());
        var down = expand.DownOperations.Cast<DropColumnOperation>().ToArray();
        Assert.That(down.Select(operation => operation.Table), Is.EquivalentTo(Tables));
        Assert.That(down.All(operation => operation.Name == Column && operation.Schema is null), Is.True);
        // The preceding migration's designer is partial. The disposable upgrade test compares the actual baseline schema.
        // Migrations after Expand must not change the five name-key tables, so Expand's target still matches them.
        Assert.That(differ.GetDifferences(Relational(expand.TargetModel), model).OfType<ITableMigrationOperation>()
            .Where(operation => Tables.Contains(operation.Table)), Is.Empty);
        Assert.That(differ.GetDifferences(Relational(migrations.ModelSnapshot!.Model), model), Is.Empty);

        IRelationalModel Relational(IModel source) => initializer.Initialize(source, designTime: true).GetRelationalModel();
    }

    private static ApplicationDbContext CreateContext() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseSqlServer(sql => sql.UseNetTopologySuite())
        .Options);

    private static void AssertAddsOnlyKeys(IReadOnlyList<MigrationOperation> operations)
    {
        Assert.That(operations, Has.Count.EqualTo(Tables.Length));
        Assert.That(operations, Is.All.TypeOf<AddColumnOperation>());
        var columns = operations.Cast<AddColumnOperation>().ToArray();
        Assert.That(columns.Select(column => column.Table), Is.EquivalentTo(Tables));
        foreach (var column in columns)
        {
            Assert.Multiple(() =>
            {
                Assert.That(column.Name, Is.EqualTo(Column), column.Table);
                Assert.That(column.Schema, Is.Null, column.Table);
                Assert.That(column.ClrType, Is.EqualTo(typeof(byte[])), column.Table);
                Assert.That(column.ColumnType, Is.EqualTo(StoreType), column.Table);
                Assert.That(column.IsNullable, Is.True, column.Table);
                Assert.That(column.DefaultValue, Is.Null, column.Table);
                Assert.That(column.DefaultValueSql, Is.Null, column.Table);
                Assert.That(column.ComputedColumnSql, Is.Null, column.Table);
                Assert.That(column.IsRowVersion, Is.False, column.Table);
            });
        }
    }
}
#endif
