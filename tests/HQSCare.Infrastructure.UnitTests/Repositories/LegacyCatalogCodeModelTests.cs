#if !NAME_KEY_DROP
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Repositories;

[TestFixture]
public sealed class LegacyCatalogCodeModelTests
{
    [TestCase(typeof(MemberOrchard), "OrchardCode", "IX_MemberOrchards_OrchardCode", null)]
    [TestCase(typeof(Zone), "ZoneCode", "IX_Zones_MemberOrchardId_ZoneCode", "MemberOrchardId")]
    [TestCase(typeof(PlantingRow), "RowCode", "IX_PlantingRows_ZoneId_RowCode", "ZoneId")]
    [TestCase(typeof(FruitType), "Code", "IX_FruitTypes_Code", null)]
    [TestCase(typeof(Variety), "Code", "UQ_Varieties_FruitType_Code", "FruitTypeId")]
    public void CodeMapping_WhenModelIsBuilt_PreservesLegacyColumnAndIsInsertOnly(
        Type aggregate, string column, string indexName, string? scope)
    {
        using var context = CreateContext();
        var mapping = context.GetService<IDesignTimeModel>().Model.FindEntityType(aggregate)!;
        var property = mapping.FindProperty(column)!;
        var index = mapping.GetIndexes().Single(i => i.GetDatabaseName() == indexName);
        var rowVersion = mapping.FindProperty("RowVersion")!;
        string[] indexedColumns = scope is null ? [column] : [scope, column];

        Assert.Multiple(() =>
        {
            Assert.That(property.IsShadowProperty(), Is.True);
            Assert.That(property.GetColumnName(), Is.EqualTo(column));
            Assert.That(property.GetColumnType(), Is.EqualTo("varchar(50)"));
            Assert.That(property.GetMaxLength(), Is.EqualTo(50));
            Assert.That(property.GetCollation(), Is.Null, "The legacy code inherits the database collation.");
            Assert.That(property.IsNullable, Is.False);
            Assert.That(property.GetBeforeSaveBehavior(), Is.EqualTo(PropertySaveBehavior.Save));
            Assert.That(property.GetAfterSaveBehavior(), Is.EqualTo(PropertySaveBehavior.Ignore));
            Assert.That(index.IsUnique, Is.True);
            Assert.That(index.Properties.Select(p => p.Name), Is.EqualTo(indexedColumns));
            Assert.That(rowVersion.IsConcurrencyToken, Is.True);
            Assert.That(rowVersion.ValueGenerated, Is.EqualTo(ValueGenerated.OnAddOrUpdate));
        });
    }

    [Test]
    public void Update_WhenFruitTypeIsDetached_DoesNotMarkLegacyCodeForUpdate()
    {
        using var context = CreateContext();
        var fruitType = FruitType.Create("Legacy fruit", "Description");
        fruitType.Update("Renamed fruit", "Description");

        var entry = context.FruitTypes.Update(fruitType);

        Assert.Multiple(() =>
        {
            Assert.That(entry.Property("Name").IsModified, Is.True);
            Assert.That(entry.Property("Code").IsModified, Is.False);
        });
    }

    [Test]
    public async Task Add_WhenFruitTypeIsNew_TracksExplicitLegacyCodeForInsert()
    {
        using var context = CreateContext();
        var repository = new FruitTypeRepository(context);
        var fruitType = FruitType.Create("Legacy fruit");

        await repository.AddAsync(fruitType, "LEGACY", discloseCodeOnNameConflict: false, CancellationToken.None);

        var entry = context.Entry(fruitType);
        Assert.Multiple(() =>
        {
            Assert.That(entry.State, Is.EqualTo(EntityState.Added));
            Assert.That(entry.Property<string>("Code").CurrentValue, Is.EqualTo("LEGACY"));
            Assert.That(context.FruitTypeInsertsWithoutCodeDisclosure, Does.Contain(fruitType.Id));
        });
    }

    [Test]
    public async Task AddAndRename_WhenVarietyWasInserted_KeepsCodeAndFruitType()
    {
        using var context = CreateContext();
        var repository = new VarietyRepository(context);
        var fruitTypeId = Guid.NewGuid();
        var variety = Variety.Create(fruitTypeId, "Original variety");

        await repository.AddAsync(variety, "LEGACY-VARIETY", discloseCodeOnConflict: false, CancellationToken.None);

        var entry = context.Entry(variety);
        Assert.That(entry.State, Is.EqualTo(EntityState.Added));
        Assert.That(context.VarietyInsertsWithoutCodeDisclosure, Does.Contain(variety.Id));
        entry.State = EntityState.Unchanged;
        variety.Update("Renamed variety", null);
        context.ChangeTracker.DetectChanges();

        Assert.Multiple(() =>
        {
            Assert.That(entry.Property(v => v.Name).IsModified, Is.True);
            Assert.That(entry.Property<string>("Code").IsModified, Is.False);
            Assert.That(entry.Property<string>("Code").CurrentValue, Is.EqualTo("LEGACY-VARIETY"));
            Assert.That(variety.FruitTypeId, Is.EqualTo(fruitTypeId));
        });
    }

    [Test]
    public async Task AddAndUpdate_WhenOrchardHasLegacyCode_ChangesDetailsWithoutChangingCodeOrOwner()
    {
        using var context = CreateContext();
        var repository = new MemberOrchardRepository(context);
        var ownerId = Guid.NewGuid();
        var orchard = MemberOrchard.Create("Original orchard", "Address", ownerId: ownerId);

        await repository.AddAsync(orchard, "LEGACY-ORCHARD", codeWasSupplied: true, CancellationToken.None);

        var entry = context.Entry(orchard);
        Assert.That(entry.State, Is.EqualTo(EntityState.Added));
        entry.State = EntityState.Unchanged;
        orchard.UpdateDetails("Renamed orchard", "New address", 42m, null);
        context.ChangeTracker.DetectChanges();

        Assert.Multiple(() =>
        {
            Assert.That(entry.Property(o => o.OrchardName).IsModified, Is.True);
            Assert.That(entry.Property<string>("OrchardCode").IsModified, Is.False);
            Assert.That(entry.Property<string>("OrchardCode").CurrentValue, Is.EqualTo("LEGACY-ORCHARD"));
            Assert.That(orchard.OwnerId, Is.EqualTo(ownerId));
        });
    }

    [TestCase(typeof(MemberOrchard), "OwnerId", typeof(User), DeleteBehavior.Restrict, false)]
    [TestCase(typeof(Zone), "MemberOrchardId", typeof(MemberOrchard), DeleteBehavior.Restrict, true)]
    [TestCase(typeof(PlantingRow), "ZoneId", typeof(Zone), DeleteBehavior.Cascade, true)]
    [TestCase(typeof(PlantPosition), "PlantingRowId", typeof(PlantingRow), DeleteBehavior.Cascade, true)]
    [TestCase(typeof(Variety), "FruitTypeId", typeof(FruitType), DeleteBehavior.Restrict, true)]
    public void ForeignKey_WhenModelIsBuilt_PreservesParentAndDeleteBehavior(
        Type dependent, string property, Type principal, DeleteBehavior behavior, bool required)
    {
        using var context = CreateContext();
        var mapping = context.Model.FindEntityType(dependent)!;
        var foreignKey = mapping.GetForeignKeys().Single(fk => fk.Properties.Single().Name == property);

        Assert.Multiple(() =>
        {
            Assert.That(foreignKey.PrincipalEntityType.ClrType, Is.EqualTo(principal));
            Assert.That(foreignKey.DeleteBehavior, Is.EqualTo(behavior));
            Assert.That(foreignKey.IsRequired, Is.EqualTo(required));
        });
    }

    [Test]
    public async Task AddAndRename_WhenZoneAndRowHaveLegacyCodes_KeepsCodesAndParentIds()
    {
        using var context = CreateContext();
        var zones = new ZoneRepository(context);
        var rows = new PlantingRowRepository(context);
        var geometry = new GeometryFactory(new PrecisionModel(), 4326);
        var from = new Coordinate(105.70, 10.00);
        var to = new Coordinate(105.71, 10.01);
        var polygon = geometry.CreatePolygon([from, new Coordinate(105.71, 10.00), to, from]);
        var orchardId = Guid.NewGuid();
        var zone = Zone.Create(orchardId, "Original zone", polygon);
        var row = PlantingRow.Create(zone.Id, "Original row", geometry.CreateLineString([from, to]));

        await zones.AddAsync(zone, "LEGACY-ZONE", codeWasSupplied: true, CancellationToken.None);
        await rows.AddAsync(row, "LEGACY-ROW", codeWasSupplied: true, CancellationToken.None);
        var zoneEntry = context.Entry(zone);
        var rowEntry = context.Entry(row);
        Assert.Multiple(() =>
        {
            Assert.That(zoneEntry.State, Is.EqualTo(EntityState.Added));
            Assert.That(rowEntry.State, Is.EqualTo(EntityState.Added));
        });
        zoneEntry.State = EntityState.Unchanged;
        rowEntry.State = EntityState.Unchanged;
        zone.UpdateDetails("Renamed zone");
        row.UpdateDetails("Renamed row");
        context.ChangeTracker.DetectChanges();

        Assert.Multiple(() =>
        {
            Assert.That(zoneEntry.Property(z => z.ZoneName).IsModified, Is.True);
            Assert.That(rowEntry.Property(r => r.RowName).IsModified, Is.True);
            Assert.That(zoneEntry.Property("ZoneCode").IsModified, Is.False);
            Assert.That(rowEntry.Property("RowCode").IsModified, Is.False);
            Assert.That(zones.GetTrackedCode(zone), Is.EqualTo("LEGACY-ZONE"));
            Assert.That(rows.GetTrackedCode(row), Is.EqualTo("LEGACY-ROW"));
            Assert.That(zone.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(row.ZoneId, Is.EqualTo(zone.Id));
        });
    }

    private static ApplicationDbContext CreateContext() => new(
        new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(sql => sql.UseNetTopologySuite())
            .Options);
}
#endif
