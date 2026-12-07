using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace HQSCare.Infrastructure.UnitTests.Repositories;

[TestFixture]
public sealed class CropSeasonStageReviewPersistenceTests
{
    [Test]
    public async Task GetForStageReviewPrecheckAsync_ReadsOwnerAndTokenWithoutLoadingCollections()
    {
        await using var connection = new OfflineSqlConnection();
        await using var context = CreateContext(connection);
        var repository = new CropSeasonRepository(context);

        await repository.GetForStageReviewPrecheckAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.That(connection.Commands, Has.Count.EqualTo(1));
        var sql = connection.Commands[0].CommandText;
        Assert.Multiple(() =>
        {
            Assert.That(sql, Does.Contain("[OwnerId]").And.Contain("[RowVersion]"));
            Assert.That(sql, Does.Not.Contain("[CropSeasonStages]").And.Not.Contain("[StageReviews]"));
            Assert.That(sql, Does.Not.Contain("[CareActions]").And.Not.Contain("[ExpectedCares]"));
        });
    }

    [TestCase(StageReviewDecision.Keep)]
    [TestCase(StageReviewDecision.Transition)]
    public async Task GetForStageReviewAsync_ReadsMutationGraphAndReviewCountInOneStatement(StageReviewDecision decision)
    {
        await using var connection = new OfflineSqlConnection();
        await using var context = CreateContext(connection);
        var repository = new CropSeasonRepository(context);

        await repository.GetForStageReviewAsync(
            Guid.NewGuid(), Guid.NewGuid(), decision, new byte[8], CancellationToken.None);

        Assert.That(connection.Commands, Has.Count.EqualTo(1));
        var sql = connection.Commands[0].CommandText;
        Assert.Multiple(() =>
        {
            Assert.That(sql, Does.Contain("[OwnerId]").And.Contain("[RowVersion]"));
            Assert.That(sql, Does.Contain("[CropSeasonStages]").And.Contain("[StageReviews]").And.Contain("COUNT(*)"));
            Assert.That(sql, Does.Not.Contain("[FieldObservations]").And.Not.Contain("[CarePlanAdjustments]"));
            if (decision == StageReviewDecision.Transition)
            {
                Assert.That(sql, Does.Contain("[ExpectedCares]").And.Contain("[CareActions]"));
                Assert.That(sql, Does.Contain("[StageOrder]").And.Contain("NotStarted"));
            }
            else
            {
                Assert.That(sql, Does.Not.Contain("[ExpectedCares]").And.Not.Contain("[CareActions]"));
            }
        });
    }

    private static ApplicationDbContext CreateContext(OfflineSqlConnection connection) =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(connection, sql => sql.UseNetTopologySuite())
            .Options);
}
