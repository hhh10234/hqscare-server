using AutoMapper;
using HQSCare.Application.Features.Orchards.Mapping;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Repositories;

[TestFixture]
public sealed class OrchardLayoutEvolutionPersistenceTests
{
    private static ApplicationDbContext CreateContext(OfflineSqlConnection connection) =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connection, sql => sql.UseNetTopologySuite())
            .Options);

    [Test]
    public void QueryFilters_OnPlantPositionsAndPlantingRows_FilterOutDeletedByDefaultAndCanBeIgnored()
    {
        var rowId = Guid.NewGuid();
        var zoneId = Guid.NewGuid();

        using var connection = new OfflineSqlConnection();
        using var context = CreateContext(connection);

        var filteredPositionsSql = context.PlantPositions
            .Where(p => p.PlantingRowId == rowId)
            .ToQueryString();

        var unfilteredPositionsSql = context.PlantPositions
            .IgnoreQueryFilters()
            .Where(p => p.PlantingRowId == rowId)
            .ToQueryString();

        var filteredRowsSql = context.PlantingRows
            .Where(r => r.ZoneId == zoneId)
            .ToQueryString();

        Assert.Multiple(() =>
        {
            Assert.That(filteredPositionsSql, Does.Contain("[IsDeleted] = CAST(0 AS bit)"));
            Assert.That(unfilteredPositionsSql, Does.Not.Contain("[IsDeleted] = CAST(0 AS bit)"));
            Assert.That(filteredRowsSql, Does.Contain("[IsDeleted] = CAST(0 AS bit)"));
            Assert.That(connection.Commands, Is.Empty);
        });
    }

    [Test]
    public async Task OrchardQueries_GetLayoutVersionsPagedAsync_SelectsOnlyLightweightMetadataWithoutCompressedPayload()
    {
        var orchardId = Guid.NewGuid();
        var cropSeasonId = Guid.NewGuid();

        await using var connection = new OfflineSqlConnection(
            readerHandler: cmd => cmd.CommandText.Contains("COUNT(*)", StringComparison.OrdinalIgnoreCase)
                ? OfflineSqlDataReader.SingleInt("Count", 0)
                : OfflineSqlDataReader.Empty());

        await using var context = CreateContext(connection);
        var mapper = new MapperConfiguration(
            cfg => cfg.AddProfile<OrchardMappingProfile>(),
            NullLoggerFactory.Instance).CreateMapper();
        var queries = new OrchardQueries(context, mapper);

        var page = await queries.GetLayoutVersionsPagedAsync(
            orchardId,
            pageNumber: 1,
            pageSize: 10,
            cropSeasonId: cropSeasonId,
            sourceType: OrchardLayoutVersion.SourceTypeManual,
            CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(page.Items, Is.Empty);
            Assert.That(page.Metadata.TotalCount, Is.EqualTo(0));
            Assert.That(connection.Commands, Has.Count.EqualTo(2));
            Assert.That(connection.Commands[0].CommandText, Does.Contain("COUNT"));
            Assert.That(connection.Commands[1].CommandText, Does.Contain("[OrchardLayoutVersions]"));
            Assert.That(connection.Commands[1].CommandText, Does.Contain("[VersionNumber]"));
            Assert.That(connection.Commands[1].CommandText, Does.Contain("[SourceType]"));
            Assert.That(
                connection.Commands.Any(c => c.CommandText.Contains("CompressedPayload", StringComparison.OrdinalIgnoreCase)),
                Is.False);
        });
    }

    [Test]
    public async Task OrchardLayoutVersionRepository_GetNextVersionNumberAsync_ConsidersDatabaseMaxAndPendingAddedEntries()
    {
        var orchardId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        await using var connection = new OfflineSqlConnection(
            readerHandler: _ => OfflineSqlDataReader.SingleInt("MaxVersion", 3));

        await using var context = CreateContext(connection);
        var repository = new OrchardLayoutVersionRepository(context);

        var fromDbOnly = await repository.GetNextVersionNumberAsync(orchardId, CancellationToken.None);

        var staged = OrchardLayoutVersion.Create(
            orchardId,
            5,
            "Pending snapshot",
            null,
            OrchardLayoutVersion.SourceTypeManual,
            null,
            null,
            DateTimeOffset.UtcNow,
            userId,
            1,
            1,
            1,
            0,
            100.0,
            [1, 2, 3]);

        await repository.AddAsync(staged, CancellationToken.None);
        var withPendingStaged = await repository.GetNextVersionNumberAsync(orchardId, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(fromDbOnly, Is.EqualTo(4));
            Assert.That(withPendingStaged, Is.EqualTo(6));
        });
    }
}
