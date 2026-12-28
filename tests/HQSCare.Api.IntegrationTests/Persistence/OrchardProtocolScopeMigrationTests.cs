using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
[NonParallelizable]
public sealed class OrchardProtocolScopeMigrationTests
{
    private const string LegacyMigration = "20261220192129_AddInputProductUnitsAndPublicationSnapshot";

    [Test]
    public async Task Expand_PreservesLegacySeasonAndRejectsRollbackAfterScopeIsWritten()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var options = HistoricalMigrationDatabase.CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await using var lease = await HistoricalMigrationDatabase.ResetAndMigrateAsync(db, LegacyMigration);

        var date = new DateOnly(2026, 12, 21);
        var assignedAt = new DateTimeOffset(date, TimeOnly.MinValue, TimeSpan.Zero);
        var fruit = FruitType.Create("VietGAP Migration Fruit");
        var variety = Variety.Create(fruit.Id, "VietGAP Migration Variety");
        var otherVariety = Variety.Create(fruit.Id, "VietGAP Other Variety");
        var orchard = MemberOrchard.Create("VietGAP Migration Orchard", "Test address");
        var polygon = new GeometryFactory(new PrecisionModel(), 4326).CreatePolygon([
            new Coordinate(106.1, 10.1), new Coordinate(106.2, 10.1), new Coordinate(106.2, 10.2),
            new Coordinate(106.1, 10.2), new Coordinate(106.1, 10.1)]);
        var zone = Zone.Create(orchard.Id, "VietGAP Migration Zone", polygon);
        await HistoricalMigrationDatabase.InsertFruitAsync(db, fruit, "VG-FRUIT", ct);
        await HistoricalMigrationDatabase.InsertVarietyAsync(db, variety, "VG-VARIETY", ct);
        await HistoricalMigrationDatabase.InsertVarietyAsync(db, otherVariety, "VG-VARIETY-02", ct);
        await HistoricalMigrationDatabase.InsertOrchardAsync(db, orchard, "VG-ORCHARD", ct);
        await HistoricalMigrationDatabase.InsertZoneAsync(db, zone, "VG-ZONE", ct);

        var lifecycleId = Guid.NewGuid();
        var stageId = Guid.NewGuid();
        var seasonalStageId = Guid.NewGuid();
        var seasonId = Guid.NewGuid();
        var adoptionId = Guid.NewGuid();
        var expenseId = Guid.NewGuid();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dbo.VarietyLifecycles (Id, VarietyId, ProtocolCode, ProtocolName, Version,
                EffectiveDate, IsCurrent, Status, ScopeType)
            VALUES ({lifecycleId}, {variety.Id}, 'VG-LEGACY', 'Legacy protocol', 1,
                {date}, 0, 'Superseded', 'DesignatedOrchards');
            INSERT INTO dbo.LifecycleStages (Id, VarietyLifecycleId, StageOrder, StageName)
            VALUES ({stageId}, {lifecycleId}, 1, 'Production');
            INSERT INTO dbo.SeasonalStages (Id, LifecycleStageId, StageOrder, StageName)
            VALUES ({seasonalStageId}, {stageId}, 1, 'Starting');
            INSERT INTO dbo.CropSeasons (Id, ZoneId, VarietyId, CurrentLifecycleStageId, BaselineLifecycleId,
                InitialSeasonalStageId, SeasonName, StartDate, Status)
            VALUES ({seasonId}, {zone.Id}, {variety.Id}, {stageId}, {lifecycleId},
                {seasonalStageId}, 'Season with historical expense', {date}, 'Active');
            INSERT INTO dbo.OperationalExpenses (Id, MemberOrchardId, ExpenseDate, Amount, Category, RelatedCropSeasonId)
            VALUES ({expenseId}, {orchard.Id}, {date}, 125.50, 'Other', {seasonId});
            INSERT INTO dbo.ProtocolAdoptions (Id, VarietyLifecycleId, MemberOrchardId, AdoptionStatus, AssignedAt,
                AcknowledgedAt, FirstAppliedCropSeasonId)
            VALUES ({adoptionId}, {lifecycleId}, {orchard.Id}, 'Adopted', {assignedAt}, {assignedAt}, {seasonId});
            """, ct);

        await lease.MigrateAsync(ct);

        var lifecycle = await db.VarietyLifecycles.AsNoTracking().SingleAsync(x => x.Id == lifecycleId, ct);
        var season = await db.CropSeasons.AsNoTracking().SingleAsync(x => x.Id == seasonId, ct);
        var adoption = await db.ProtocolAdoptions.AsNoTracking().SingleAsync(x => x.Id == adoptionId, ct);
        var expense = await db.OperationalExpenses.AsNoTracking().SingleAsync(x => x.Id == expenseId, ct);
        Assert.Multiple(() =>
        {
            Assert.That(lifecycle.ProtocolName, Is.EqualTo("Legacy protocol"));
            Assert.That(lifecycle.EffectiveTo, Is.Null);
            Assert.That(lifecycle.BaseLifecycleId, Is.Null);
            Assert.That(season.BaselineLifecycleId, Is.EqualTo(lifecycleId));
            Assert.That(season.InitialSeasonalStageId, Is.EqualTo(seasonalStageId));
            Assert.That(adoption.AcknowledgmentSource, Is.Null);
            Assert.That(adoption.FirstAppliedCropSeasonId, Is.EqualTo(seasonId));
            Assert.That(expense.RelatedCropSeasonId, Is.EqualTo(seasonId));
            Assert.That(expense.Amount, Is.EqualTo(125.50m));
        });
        Assert.That(await db.SeasonalCarePlans.AnyAsync(x => x.CropSeasonId == seasonId, ct), Is.False);
        Assert.That(await db.ProtocolOrchardScopes.AnyAsync(ct), Is.False);

        await lease.MigrateAsync(ct, LegacyMigration);
        await lease.MigrateAsync(ct);

        var scopeId = Guid.NewGuid();
        Task InsertScopeAsync(Guid id, Guid targetVarietyId, DateOnly endDate)
            => db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO dbo.ProtocolOrchardScopes (Id, VarietyLifecycleId, VarietyId, MemberOrchardId, ValidFrom, ValidTo, State)
                VALUES ({id}, {lifecycleId}, {targetVarietyId}, {orchard.Id}, {date}, {endDate}, 'Granted');
                """, ct);

        Assert.That(
            Assert.ThrowsAsync<SqlException>(() => InsertScopeAsync(Guid.NewGuid(), otherVariety.Id, date))?.Number,
            Is.EqualTo(547));
        Assert.That(
            Assert.ThrowsAsync<SqlException>(() => InsertScopeAsync(Guid.NewGuid(), variety.Id, date.AddDays(-1)))?.Number,
            Is.EqualTo(547));
        await InsertScopeAsync(scopeId, variety.Id, date);
        Assert.That(
            Assert.ThrowsAsync<SqlException>(() => InsertScopeAsync(Guid.NewGuid(), variety.Id, date))?.Number,
            Is.EqualTo(2601));

        Assert.That(Assert.ThrowsAsync<SqlException>(() => lease.MigrateAsync(ct, LegacyMigration))?.Number, Is.EqualTo(50010));
        var scope = await db.ProtocolOrchardScopes.AsNoTracking().SingleAsync(x => x.Id == scopeId, ct);
        Assert.Multiple(() =>
        {
            Assert.That(scope.State, Is.EqualTo(ProtocolOrchardScopeState.Granted));
            Assert.That(scope.ValidTo, Is.EqualTo(date));
            Assert.That(scope.RowVersion, Has.Length.EqualTo(8));
        });

        await lease.MigrateAsync(ct);
        var handler = User.Create("holdhandler", "handler@example.test", "unused", "Handler", role: Roles.CooperativeRepresentative);
        var verifier = User.Create("holdverifier", "verifier@example.test", "unused", "Verifier", role: Roles.CooperativeRepresentative);
        var placed = DeliveryHold.Place(seasonId, Guid.NewGuid(), "Migration fixture", handler.Id, verifier.Id, assignedAt);
        Assert.That(placed.IsSuccess, Is.True);
        var hold = placed.Value;
        await db.AddRangeAsync([handler, verifier, hold], ct);
        await db.SaveChangesAsync(ct);
        const string beforeHolds = "20261223062836_ExpandOrchardProtocolScopes";
        Assert.That(Assert.ThrowsAsync<SqlException>(() => lease.MigrateAsync(ct, beforeHolds))?.Number, Is.EqualTo(50025));
        Assert.That(hold.Release(verifier.Id, "Fixture evidence", assignedAt.AddHours(1)).IsSuccess, Is.True);
        await db.SaveChangesAsync(ct);
        Assert.That(Assert.ThrowsAsync<SqlException>(() => lease.MigrateAsync(ct, beforeHolds))?.Number, Is.EqualTo(50025));
        var retained = await db.Set<DeliveryHold>().AsNoTracking().SingleAsync(h => h.Id == hold.Id, ct);
        Assert.That(retained.ReleaseReference, Is.EqualTo("Fixture evidence"));
        Assert.That(retained.ReleasedAt, Is.EqualTo(assignedAt.AddHours(1)));

        await lease.MigrateAsync(ct);
        var request = Guid.NewGuid();
        db.Add(SeasonOperation.Record(seasonId, request, handler.Id, assignedAt, "audit", "{}", "[]"));
        await db.SaveChangesAsync(ct);
        const string beforeOperations = "20261223124944_ExpandDeliveryHolds";
        Assert.That(Assert.ThrowsAsync<SqlException>(() => lease.MigrateAsync(ct, beforeOperations))?.Number, Is.EqualTo(50026));
        db.ChangeTracker.Clear();
        await lease.MigrateAsync(ct);
        Assert.That(await db.Set<SeasonOperation>().AsNoTracking().CountAsync(r => r.RequestId == request, ct), Is.EqualTo(1));
        Assert.That(await db.ProtocolOrchardScopes.AsNoTracking().AnyAsync(r => r.Id == scopeId, ct), Is.True);
    }
}
