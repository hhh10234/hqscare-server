#if NAME_KEY_DROP
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Repositories;

[TestFixture]
public sealed class CatalogCodeDropModelTests
{
    private const string NameKey = "NormalizedNameKey";

    [TestCase(typeof(MemberOrchard), "MemberOrchards", "OrchardCode", "IX_MemberOrchards_OrchardCode")]
    [TestCase(typeof(Zone), "Zones", "ZoneCode", "IX_Zones_MemberOrchardId_ZoneCode")]
    [TestCase(typeof(PlantingRow), "PlantingRows", "RowCode", "IX_PlantingRows_ZoneId_RowCode")]
    [TestCase(typeof(FruitType), "FruitTypes", "Code", "IX_FruitTypes_Code")]
    [TestCase(typeof(Variety), "Varieties", "Code", "UQ_Varieties_FruitType_Code")]
    public void RuntimeModel_WhenMapped_OmitsLegacyCodeAndKeepsNameKeyAndVersion(
        Type aggregateType, string tableName, string codeColumn, string codeIndex)
    {
        using var context = CreateContext();
        var model = context.GetService<IDesignTimeModel>().Model;
        var entity = model.FindEntityType(aggregateType)!;
        var table = model.GetRelationalModel().Tables.Single(table => table.Name == tableName);
        var key = entity.FindProperty(NameKey)!;
        var version = entity.FindProperty("RowVersion")!;

        Assert.Multiple(() =>
        {
            Assert.That(table.Columns.Select(column => column.Name), Does.Not.Contain(codeColumn));
            Assert.That(table.Indexes.Select(index => index.Name), Does.Not.Contain(codeIndex));
            Assert.That(entity.FindProperty(codeColumn), Is.Null);
            Assert.That(entity.FindPrimaryKey()!.Properties.Single().Name, Is.EqualTo("Id"));
            Assert.That(key.ClrType, Is.EqualTo(typeof(byte[])));
            Assert.That(key.GetColumnType(), Is.EqualTo("varbinary(1683)"));
            Assert.That(version.IsConcurrencyToken, Is.True);
            Assert.That(version.ValueGenerated, Is.EqualTo(ValueGenerated.OnAddOrUpdate));
            Assert.That(version.GetColumnType(), Is.EqualTo("rowversion"));
        });
    }

    [TestCase(typeof(MemberOrchard), nameof(MemberOrchard.OwnerId), typeof(User), DeleteBehavior.Restrict, false)]
    [TestCase(typeof(Zone), nameof(Zone.MemberOrchardId), typeof(MemberOrchard), DeleteBehavior.Restrict, true)]
    [TestCase(typeof(PlantingRow), nameof(PlantingRow.ZoneId), typeof(Zone), DeleteBehavior.Cascade, true)]
    [TestCase(typeof(PlantPosition), nameof(PlantPosition.PlantingRowId), typeof(PlantingRow), DeleteBehavior.Cascade, true)]
    [TestCase(typeof(Variety), nameof(Variety.FruitTypeId), typeof(FruitType), DeleteBehavior.Restrict, true)]
    public void RuntimeModel_WhenMapped_KeepsParentRelationship(
        Type dependent, string column, Type principal, DeleteBehavior deleteBehavior, bool required)
    {
        using var context = CreateContext();
        var entity = context.Model.FindEntityType(dependent)!;
        var foreignKey = entity.GetForeignKeys().Single(key => key.Properties.Count == 1 && key.Properties[0].Name == column);

        Assert.Multiple(() =>
        {
            Assert.That(foreignKey.PrincipalEntityType.ClrType, Is.EqualTo(principal));
            Assert.That(foreignKey.DeleteBehavior, Is.EqualTo(deleteBehavior));
            Assert.That(foreignKey.IsRequired, Is.EqualTo(required));
        });
    }

    [TestCase(typeof(MemberOrchard), nameof(MemberOrchard.Boundary), "geometry")]
    [TestCase(typeof(Zone), nameof(Zone.ZonePolygon), "geometry")]
    [TestCase(typeof(PlantingRow), nameof(PlantingRow.RowLineGeometry), "geometry")]
    [TestCase(typeof(PlantPosition), nameof(PlantPosition.PositionCode), "int")]
    public void RuntimeModel_WhenMapped_KeepsSpatialColumnTypes(Type aggregateType, string column, string storeType)
    {
        using var context = CreateContext();
        var entity = context.Model.FindEntityType(aggregateType)!;
        Assert.That(entity.FindProperty(column)!.GetColumnType(), Is.EqualTo(storeType));
    }

    [TestCase(typeof(Unit), nameof(Unit.Code))]
    [TestCase(typeof(OutputContract), nameof(OutputContract.ContractCode))]
    [TestCase(typeof(OrchardSupplyRequest), nameof(OrchardSupplyRequest.RequestCode))]
    [TestCase(typeof(InputHandover), nameof(InputHandover.HandoverCode))]
    [TestCase(typeof(DeliveryLot), nameof(DeliveryLot.LotCode))]
    [TestCase(typeof(SupplierDelivery), nameof(SupplierDelivery.DeliveryReference))]
    public void RuntimeModel_WhenMapped_KeepsUnrelatedCodes(Type aggregateType, string column)
    {
        using var context = CreateContext();
        var entity = context.GetService<IDesignTimeModel>().Model.FindEntityType(aggregateType)!;
        var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());

        Assert.That(entity.FindProperty(column)?.GetColumnName(table), Is.EqualTo(column));
    }

    [Test]
    public async Task SaveChangesAsync_WhenStagingFiveCatalogNames_WritesTheV1GoldenBytes()
    {
        const string name = "AⰯZ";
        var expectedKey = Convert.FromHexString("61005F2C7A0001");
        using var context = CreateContext(new SuppressDatabaseSave());
        var geometry = new GeometryFactory(new PrecisionModel(), 4326);
        var orchard = MemberOrchard.Create(name, "Test address");
        var zone = Zone.Create(orchard.Id, name, geometry.CreatePolygon([
            new Coordinate(105.70, 10.00), new Coordinate(105.80, 10.00), new Coordinate(105.80, 10.10),
            new Coordinate(105.70, 10.10), new Coordinate(105.70, 10.00)]));
        var row = PlantingRow.Create(zone.Id, name, geometry.CreateLineString([
            new Coordinate(105.72, 10.02), new Coordinate(105.74, 10.04)]));
        var fruitType = FruitType.Create(name);
        var variety = Variety.Create(fruitType.Id, name);
        await context.AddRangeAsync(orchard, zone, row, fruitType, variety);

        await context.SaveChangesAsync(acceptAllChangesOnSuccess: false, CancellationToken.None);

        object[] aggregates = [orchard, zone, row, fruitType, variety];
        Assert.Multiple(() =>
        {
            foreach (var aggregate in aggregates)
            {
                Assert.That(context.Entry(aggregate).Property(NameKey).CurrentValue,
                    Is.EqualTo(expectedKey), aggregate.GetType().Name);
            }
        });
    }

    private static ApplicationDbContext CreateContext(SaveChangesInterceptor? interceptor = null)
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(sql => sql.UseNetTopologySuite());
        if (interceptor is not null)
        {
            options.AddInterceptors(interceptor);
        }

        return new ApplicationDbContext(options.Options);
    }

    private sealed class SuppressDatabaseSave : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
    }
}
#endif
