#if !NAME_KEY_DROP && !NAME_KEY_ENFORCE
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public sealed class MandatoryCareSchedulingUpgradeTests
{
    private const string PreviousMigration = "20261205141700_RestrictVerifiedCareOccurrenceDeletion";

    [Test]
    public async Task Upgrade_FromPhiRelease_PreservesExistingTaskIdentityStateAndExecutionFields()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var approved = CustomWebApplicationFactory.GetIntegrationConnectionString();
        var target = new SqlConnectionStringBuilder(approved)
        {
            InitialCatalog = $"HQSCareMandatoryLegacy_{Guid.NewGuid():N}_IntegrationTests",
            Pooling = false
        };
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(target.ConnectionString, sql => sql.UseNetTopologySuite()).Options;
        await using var db = new ApplicationDbContext(options);
        Assert.That(await db.Database.CanConnectAsync(ct), Is.False, "The disposable database must be new.");

        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(PreviousMigration, ct);
            var orchardId = Guid.NewGuid();
            var zoneId = Guid.NewGuid();
            var taskId = Guid.NewGuid();
            var date = new DateOnly(2026, 12, 1);
            var createdAt = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address, Status)
                VALUES ({orchardId}, 'ORC-MC', 'Legacy orchard', 'Legacy address', 'Active');
                INSERT INTO Zones (Id, MemberOrchardId, ZoneCode, ZoneName, ZonePolygon)
                VALUES ({zoneId}, {orchardId}, 'ZONE-MC', 'Legacy zone',
                    geometry::STGeomFromText('POLYGON((106.1 10.1, 106.2 10.1, 106.2 10.2, 106.1 10.2, 106.1 10.1))', 4326));
                INSERT INTO CareTasks (Id, MemberOrchardId, TaskType, TargetScope, TargetZoneId,
                    ExecutionDate, ExecutionMethod, Status, IsInvitationActive, CreatedAt, CompletedAt)
                VALUES ({taskId}, {orchardId}, 'RoutineCare', 'Zone', {zoneId}, {date}, 'Worker', 'Completed', 0, {createdAt}, {createdAt});
                """, ct);
            var tokenBefore = await db.Database.SqlQuery<string>(
                $"SELECT CONVERT(varchar(18), RowVersion, 1) AS [Value] FROM CareTasks WHERE Id = {taskId}").SingleAsync(ct);

            await migrator.MigrateAsync(cancellationToken: ct);
            var task = await db.Set<CareTask>().AsNoTracking().SingleAsync(item => item.Id == taskId, ct);
            var tokenAfter = await db.Database.SqlQuery<string>(
                $"SELECT CONVERT(varchar(18), RowVersion, 1) AS [Value] FROM CareTasks WHERE Id = {taskId}").SingleAsync(ct);
            var applied = await db.Database.GetAppliedMigrationsAsync(ct);

            Assert.Multiple(() =>
            {
                Assert.That(applied.Last(), Is.Not.EqualTo(PreviousMigration));
                Assert.That(task.Id, Is.EqualTo(taskId));
                Assert.That(task.MemberOrchardId, Is.EqualTo(orchardId));
                Assert.That(task.TargetZoneId, Is.EqualTo(zoneId));
                Assert.That(task.TargetScope, Is.EqualTo(CareTaskTargetScope.Zone));
                Assert.That(task.ExecutionDate, Is.EqualTo(date));
                Assert.That(task.ExecutionMethod, Is.EqualTo(CareTaskExecutionMethod.Worker));
                Assert.That(task.Status, Is.EqualTo(CareTaskStatus.Completed));
                Assert.That(task.CompletedAt, Is.EqualTo(createdAt));
                Assert.That(task.IsPlanGenerated, Is.False);
                Assert.That(tokenAfter, Is.EqualTo(tokenBefore));
            });
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }
}
#endif
