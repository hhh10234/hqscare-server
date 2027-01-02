using System.Reflection;
using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Migrations;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
[NonParallelizable]
public sealed class MultipleOrchardsMigrationIntegrationTests
{
    [TestCase(0)]
    [TestCase(1)]
    public async Task DownThenUp_WithUnambiguousOwnership_PreservesDataAndForeignKey(int count)
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(CustomWebApplicationFactory.GetIntegrationConnectionString(), sql => sql.UseNetTopologySuite())
            .Options);
        CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(db.Database.GetConnectionString()!);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            // Only test-database state is changed, under a rollback transaction. Other fixtures may have seeded multi-owners.
            await db.MemberOrchards.ExecuteUpdateAsync(setters => setters.SetProperty(o => o.OwnerId, (Guid?)null), ct);
            var suffix = Guid.NewGuid().ToString("N");
            var owner = User.Create($"migration_{suffix}", $"{suffix}@example.com", "test-hash", "Migration Owner", null, Roles.OrchardOwner);
            db.Users.Add(owner);
            var orchard = MemberOrchard.Create($"Migration orchard {suffix}", "Test Address", ownerId: count == 1 ? owner.Id : null);
            db.MemberOrchards.Add(orchard);
            db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", $"MIG_{suffix}".ToUpperInvariant());
            var polygon = new GeometryFactory(new PrecisionModel(), 4326).CreatePolygon([
                new Coordinate(106, 21), new Coordinate(106.01, 21), new Coordinate(106.01, 21.01),
                new Coordinate(106, 21.01), new Coordinate(106, 21)]);
            var zone = Zone.Create(orchard.Id, $"Migration zone {suffix}", polygon);
            db.Zones.Add(zone);
            db.Entry(zone).SetLegacyCatalogCode("ZoneCode", $"MZ_{suffix}".ToUpperInvariant());
            var history = ChangeHistory.Create("MemberOrchard", orchard.Id, "Create", null, null, null, null,
                owner.Id, ActorType.User, DateTimeOffset.UtcNow);
            db.ChangeHistories.Add(history);
            await db.SaveChangesAsync(ct);

            await ApplyOperationsAsync(db, "Down", ct);
            Assert.That(await IsOwnerIndexUniqueAsync(db, ct), Is.EqualTo(1));
            await ApplyOperationsAsync(db, "Up", ct);
            Assert.That(await IsOwnerIndexUniqueAsync(db, ct), Is.Zero);
            db.ChangeTracker.Clear();
            var saved = await db.MemberOrchards.AsNoTracking().SingleAsync(o => o.Id == orchard.Id, ct);
            var savedZone = await db.Zones.AsNoTracking().SingleAsync(z => z.Id == zone.Id, ct);
            var savedHistory = await db.ChangeHistories.AsNoTracking().SingleAsync(h => h.Id == history.Id, ct);
            var foreignKey = await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM sys.foreign_keys
                WHERE parent_object_id = OBJECT_ID(N'dbo.MemberOrchards')
                  AND referenced_object_id = OBJECT_ID(N'dbo.Users') AND delete_referential_action = 0
                """).SingleAsync(ct);
            Assert.Multiple(() =>
            {
                Assert.That(saved.OwnerId, Is.EqualTo(count == 1 ? owner.Id : (Guid?)null));
                Assert.That(saved.OrchardName, Is.EqualTo(orchard.OrchardName));
                Assert.That(saved.Address, Is.EqualTo(orchard.Address));
                Assert.That(savedZone.MemberOrchardId, Is.EqualTo(orchard.Id));
                Assert.That(savedZone.ZonePolygon.EqualsExact(polygon), Is.True);
                Assert.That(savedHistory.ChangedBy, Is.EqualTo(owner.Id));
                Assert.That(savedHistory.EntityId, Is.EqualTo(orchard.Id));
                Assert.That(foreignKey, Is.EqualTo(1));
            });
        }
        finally
        {
            await transaction.RollbackAsync(CancellationToken.None);
        }
    }

    [Test]
    public async Task Down_WithMultipleOrchardsForOneOwner_RefusesWithoutChangingRowsOrIndex()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        await using var db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(CustomWebApplicationFactory.GetIntegrationConnectionString(), sql => sql.UseNetTopologySuite())
            .Options);
        CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(db.Database.GetConnectionString()!);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var suffix = Guid.NewGuid().ToString("N");
            var owner = User.Create($"migration_{suffix}", $"{suffix}@example.com", "test-hash", "Migration Owner", null, Roles.OrchardOwner);
            db.Users.Add(owner);
            for (var index = 0; index < 2; index++)
            {
                var orchard = MemberOrchard.Create($"Migration {index} {suffix}", "Test Address", ownerId: owner.Id);
                db.MemberOrchards.Add(orchard);
                db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", $"MIG_{index}_{suffix}".ToUpperInvariant());
            }

            await db.SaveChangesAsync(ct);
            var before = await db.MemberOrchards.AsNoTracking().Where(o => o.OwnerId == owner.Id).OrderBy(o => o.Id)
                .Select(o => new { o.Id, o.OwnerId, o.OrchardName, o.Address }).ToListAsync(ct);
            var error = Assert.ThrowsAsync<SqlException>(() => ApplyOperationsAsync(db, "Down", ct));
            Assert.That(error!.Number, Is.EqualTo(51000));
            var after = await db.MemberOrchards.AsNoTracking().Where(o => o.OwnerId == owner.Id).OrderBy(o => o.Id)
                .Select(o => new { o.Id, o.OwnerId, o.OrchardName, o.Address }).ToListAsync(ct);
            Assert.That(after, Is.EqualTo(before));
            Assert.That(after, Has.Count.EqualTo(2));
            Assert.That(await IsOwnerIndexUniqueAsync(db, ct), Is.Zero);
        }
        finally
        {
            await transaction.RollbackAsync(CancellationToken.None);
        }
    }

    private static async Task ApplyOperationsAsync(ApplicationDbContext db, string direction, CancellationToken ct)
    {
        var migration = new AllowMultipleOrchardsPerOwner();
        var builder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        var method = typeof(AllowMultipleOrchardsPerOwner).GetMethod(direction, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Migration direction is missing.");
        method.Invoke(migration, [builder]);
        Assert.That(builder.Operations.All(o => o is SqlOperation or DropIndexOperation or CreateIndexOperation), Is.True);
        var generator = db.GetService<IMigrationsSqlGenerator>();
        foreach (var command in generator.Generate(builder.Operations, db.Model))
        {
            await db.Database.ExecuteSqlRawAsync(command.CommandText, ct);
        }
    }

    private static Task<int> IsOwnerIndexUniqueAsync(ApplicationDbContext db, CancellationToken ct) =>
        db.Database.SqlQuery<int>($"""
            SELECT CONVERT(int, is_unique) AS [Value] FROM sys.indexes
            WHERE object_id = OBJECT_ID(N'dbo.MemberOrchards') AND name = N'IX_MemberOrchards_OwnerId'
            """).SingleAsync(ct);
}
