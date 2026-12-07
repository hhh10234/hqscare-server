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

    [Test]
    public void HybridDeleteAndOrchardLayoutVersionModelMetadata_ShouldDeclareFiltersAndConstraints()
    {
        var rowType = _model.FindEntityType(typeof(PlantingRow))!;
        var posType = _model.FindEntityType(typeof(PlantPosition))!;
        var versionType = _model.FindEntityType(typeof(OrchardLayoutVersion))!;

        var posCodeIndex = posType.GetIndexes()
            .FirstOrDefault(i => i.GetDatabaseName() == "IX_PlantPositions_PlantingRowId_PositionCode");
        var sourceTypeCheck = versionType.GetCheckConstraints()
            .FirstOrDefault(c => c.Name == "CK_OrchardLayoutVersions_SourceType");

        Assert.Multiple(() =>
        {
            Assert.That(rowType.FindProperty(nameof(PlantingRow.IsDeleted)), Is.Not.Null);
            Assert.That(rowType.FindProperty(nameof(PlantingRow.DeletedAt)), Is.Not.Null);
            Assert.That(rowType.GetDeclaredQueryFilters(), Is.Not.Empty);

            Assert.That(posType.FindProperty(nameof(PlantPosition.IsDeleted)), Is.Not.Null);
            Assert.That(posType.FindProperty(nameof(PlantPosition.DeletedAt)), Is.Not.Null);
            Assert.That(posType.GetDeclaredQueryFilters(), Is.Not.Empty);
            Assert.That(posCodeIndex, Is.Not.Null);
            Assert.That(posCodeIndex!.IsUnique, Is.True);
            Assert.That(posCodeIndex.GetFilter(), Is.EqualTo("[IsDeleted] = 0"));

            Assert.That(versionType.GetTableName(), Is.EqualTo("OrchardLayoutVersions"));
            Assert.That(versionType.FindProperty("Id")!.ValueGenerated, Is.EqualTo(ValueGenerated.Never));
            Assert.That(versionType.FindProperty(nameof(OrchardLayoutVersion.CompressedPayload))!.GetColumnType(), Is.EqualTo("varbinary(max)"));
            Assert.That(sourceTypeCheck, Is.Not.Null);
            Assert.That(sourceTypeCheck!.Sql, Is.EqualTo("[SourceType] IN ('Manual', 'AutoBeforeRelocate', 'CropSeasonClosed')"));
        });
    }
}
