using HQSCare.Api.Design;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class DesignTimeDbContextFactoryTests
{
    [Test]
    public void Factory_ShouldImplement_IDesignTimeDbContextFactory()
    {
        var factoryType = typeof(ApplicationDbContextFactory);
        var expectedInterface = typeof(Microsoft.EntityFrameworkCore.Design.IDesignTimeDbContextFactory<ApplicationDbContext>);

        Assert.That(expectedInterface.IsAssignableFrom(factoryType), Is.True,
            "ApplicationDbContextFactory must implement IDesignTimeDbContextFactory<ApplicationDbContext>.");
    }

    [Test]
    public void Factory_CreateDbContext_ShouldConfigureSqlServerWithNtsAndMigrationsAssembly_WithoutConnectionString()
    {
        var factory = new ApplicationDbContextFactory();
        using var context = factory.CreateDbContext([]);

        Assert.Multiple(() =>
        {
            Assert.That(context, Is.Not.Null);
            Assert.That(context.Database.ProviderName, Is.EqualTo("Microsoft.EntityFrameworkCore.SqlServer"));

            var connectionString = context.Database.GetConnectionString();
            Assert.That(connectionString, Is.Null.Or.Empty,
                "Design-time factory must not configure any connection string.");

            var options = context.GetService<IDbContextOptions>();
            var relationalExtension = options.Extensions.OfType<RelationalOptionsExtension>().FirstOrDefault();
            Assert.That(relationalExtension, Is.Not.Null);
            Assert.That(relationalExtension!.MigrationsAssembly, Is.EqualTo(typeof(ApplicationDbContext).Assembly.FullName));

            var designTimeModel = context.GetService<IDesignTimeModel>().Model;
            var zoneEntity = designTimeModel.FindEntityType(typeof(Zone));
            Assert.That(zoneEntity, Is.Not.Null);

            var polyProp = zoneEntity!.FindProperty(nameof(Zone.ZonePolygon));
            Assert.That(polyProp, Is.Not.Null);
            Assert.That(polyProp!.GetColumnType(), Is.EqualTo("geometry"));

            var rowEntity = designTimeModel.FindEntityType(typeof(PlantingRow));
            Assert.That(rowEntity, Is.Not.Null);
            var lineProp = rowEntity!.FindProperty(nameof(PlantingRow.RowLineGeometry));
            Assert.That(lineProp, Is.Not.Null);
            Assert.That(lineProp!.GetColumnType(), Is.EqualTo("geometry"));

            var posEntity = designTimeModel.FindEntityType(typeof(PlantPosition));
            Assert.That(posEntity, Is.Not.Null);
            var pointProp = posEntity!.FindProperty(nameof(PlantPosition.Coordinates));
            Assert.That(pointProp, Is.Not.Null);
            Assert.That(pointProp!.GetColumnType(), Is.EqualTo("geometry"));
        });
    }
}
