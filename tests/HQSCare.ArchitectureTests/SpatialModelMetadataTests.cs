using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using NUnit.Framework;

namespace HQSCare.ArchitectureTests;

[TestFixture]
public class SpatialModelMetadataTests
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
    public void ZoneModelMetadata_ShouldDeclareSpatialCheckConstraints()
    {
        var entityType = _model.FindEntityType(typeof(Zone));
        Assert.That(entityType, Is.Not.Null, "Zone entity type must be registered in DbContext model.");

        var validCheck = entityType!.GetCheckConstraints().FirstOrDefault(c => c.Name == "CK_Zones_ZonePolygon_Valid");
        var sridCheck = entityType.GetCheckConstraints().FirstOrDefault(c => c.Name == "CK_Zones_ZonePolygon_Srid4326");

        Assert.Multiple(() =>
        {
            Assert.That(validCheck, Is.Not.Null);
            Assert.That(validCheck!.Sql, Is.EqualTo("[ZonePolygon].STIsValid() = 1"));

            Assert.That(sridCheck, Is.Not.Null);
            Assert.That(sridCheck!.Sql, Is.EqualTo("[ZonePolygon].STSrid = 4326"));
        });
    }

    [Test]
    public void PlantingRowModelMetadata_ShouldDeclareSpatialCheckConstraints()
    {
        var entityType = _model.FindEntityType(typeof(PlantingRow));
        Assert.That(entityType, Is.Not.Null, "PlantingRow entity type must be registered in DbContext model.");

        var validCheck = entityType!.GetCheckConstraints().FirstOrDefault(c => c.Name == "CK_PlantingRows_RowLineGeometry_Valid");
        var sridCheck = entityType.GetCheckConstraints().FirstOrDefault(c => c.Name == "CK_PlantingRows_RowLineGeometry_Srid4326");

        Assert.Multiple(() =>
        {
            Assert.That(validCheck, Is.Not.Null);
            Assert.That(validCheck!.Sql, Is.EqualTo("[RowLineGeometry].STIsValid() = 1"));

            Assert.That(sridCheck, Is.Not.Null);
            Assert.That(sridCheck!.Sql, Is.EqualTo("[RowLineGeometry].STSrid = 4326"));
        });
    }

    [Test]
    public void PlantPositionModelMetadata_ShouldDeclareSpatialAndPositionCodeCheckConstraints()
    {
        var entityType = _model.FindEntityType(typeof(PlantPosition));
        Assert.That(entityType, Is.Not.Null, "PlantPosition entity type must be registered in DbContext model.");

        var codeCheck = entityType!.GetCheckConstraints().FirstOrDefault(c => c.Name == "CK_PlantPositions_PositionCode_Positive");
        var validCheck = entityType.GetCheckConstraints().FirstOrDefault(c => c.Name == "CK_PlantPositions_Coordinates_Valid");
        var sridCheck = entityType.GetCheckConstraints().FirstOrDefault(c => c.Name == "CK_PlantPositions_Coordinates_Srid4326");

        Assert.Multiple(() =>
        {
            Assert.That(codeCheck, Is.Not.Null);
            Assert.That(codeCheck!.Sql, Is.EqualTo("[PositionCode] > 0"));

            Assert.That(validCheck, Is.Not.Null);
            Assert.That(validCheck!.Sql, Is.EqualTo("[Coordinates].STIsValid() = 1"));

            Assert.That(sridCheck, Is.Not.Null);
            Assert.That(sridCheck!.Sql, Is.EqualTo("[Coordinates].STSrid = 4326"));
        });
    }

    [Test]
    public void PlantModelMetadata_ShouldDeclareLifecycleStatusCheckConstraint()
    {
        var entityType = _model.FindEntityType(typeof(Plant));
        Assert.That(entityType, Is.Not.Null, "Plant entity type must be registered in DbContext model.");

        var statusCheck = entityType!.GetCheckConstraints().FirstOrDefault(c => c.Name == "CK_Plants_LifecycleStatus");

        Assert.Multiple(() =>
        {
            Assert.That(statusCheck, Is.Not.Null);
            Assert.That(statusCheck!.Sql, Is.EqualTo("[LifecycleStatus] IN ('Active', 'Dead', 'Removed', 'Ended')"));
        });
    }
}
