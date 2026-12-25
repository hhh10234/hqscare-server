using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using NetTopologySuite.Geometries;

namespace HQSCare.Api.IntegrationTests.Persistence;

// AMENDMENT-v0.7 §A2 migration: lots inspected before the receipt step count as received in full; lots awaiting receipt stay Delivered.
[TestFixture]
[NonParallelizable]
public class DeliveryLotReceiptMigrationIntegrationTests
{
    private const string PreviousMigration = "20261221100000_AddSupplyRequestTermsVersion";

    [Test]
    public async Task Upgrade_BackfillsReceiptOfInspectedLotsOnly()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var options = HistoricalMigrationDatabase.CreateOptions();
        await using var db = new ApplicationDbContext(options);
        // Seed through the current model, step back to the previous schema, then add the lots as they were stored before v0.7.
        await using var lease = await HistoricalMigrationDatabase.ResetAndMigrateAsync(db);
        var day = new DateOnly(2026, 12, 10);
        var now = new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);
        var inspectedAt = now.AddHours(2);
        var inspector = Guid.NewGuid();
        var inspectedId = Guid.NewGuid();
        var pendingId = Guid.NewGuid();
        try
        {
            var fruit = FruitType.Create("Receipt Test Fruit");
            var unit = Unit.Create("RC-UNIT", "Receipt Test Unit");
            var variety = Variety.Create(fruit.Id, "Receipt Test Variety");
            var orchard = MemberOrchard.Create("Receipt Test Orchard", "Test Address");
            var polygon = new GeometryFactory(new PrecisionModel(), 4326).CreatePolygon([
                new Coordinate(106.1, 10.1), new Coordinate(106.2, 10.1), new Coordinate(106.2, 10.2),
                new Coordinate(106.1, 10.2), new Coordinate(106.1, 10.1)]);
            var zone = Zone.Create(orchard.Id, "Receipt Test Zone", polygon);
            await db.AddRangeAsync([fruit, variety, orchard, zone, unit], ct);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = "RC_ORCHARD";
            db.Entry(fruit).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize("RC_FRUIT");
            db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize("RC_VARIETY");
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "RC_ZONE";
#endif
            var lifecycle = VarietyLifecycle.Create(orchard.Id, variety.Id, day, 1).Value;
            var stage = lifecycle.AddLifecycleStage(10, "Production").Value;
            var seasonal = stage.AddSeasonalStage(10, "Harvest").Value;
            db.VarietyLifecycles.Add(lifecycle);
            await db.SaveChangesAsync(ct);
            var season = CropSeason.Create(zone.Id, variety.Id, stage.Id, lifecycle.Id, seasonal.Id,
                "Receipt Test Season", day, baselineLifecycle: lifecycle, zone: zone).Value;
            var contract = OutputContract.Create("RC-CONTRACT", "Test Buyer", day, day.AddMonths(1)).Value;
            var item = contract.AddItem(fruit.Id, unit.Id, "Grade A", 100m, 1000m, day.AddDays(10)).Value;
            var request = OrchardSupplyRequest.Create(contract.Id, "RC-REQUEST").Value;
            var supply = request.AddItem(item.Id, 50m, "Grade A", day.AddDays(3), day.AddDays(10), 12_000m).Value;
            request.Publish(day);
            var supplyId = supply.Id;
            await db.AddRangeAsync([season, contract, request], ct);
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();

            await lease.MigrateAsync(ct, PreviousMigration);
            // Raw SQL: the current model maps the receipt and disposition columns this migration adds.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO DeliveryLots (Id,LotCode,MemberOrchardId,SupplyRequestItemId,CropSeasonId,ZoneId,
                    DeliveryDate,DeliveredQuantity,DeliveredAt,Status,DeliveryInformation,AcceptedQuantity,RejectedQuantity,
                    QualityResult,RejectionReason,InspectedAt,InspectedBy,CreatedAt)
                VALUES ({inspectedId},{"RC-INSPECTED"},{orchard.Id},{supplyId},{season.Id},{zone.Id},{day},{10m},{now},{2},
                        {"Collection point"},{8m},{2m},{"Partial"},{"Bruised"},{inspectedAt},{inspector},{now}),
                       ({pendingId},{"RC-PENDING"},{orchard.Id},{supplyId},{season.Id},{zone.Id},{day},{5m},{now},{1},
                        {"Collection point"},NULL,NULL,NULL,NULL,NULL,NULL,{now});
                """, ct);

            await lease.MigrateAsync(ct);

            await using var readDb = new ApplicationDbContext(options);
            var inspected = await readDb.DeliveryLots.AsNoTracking().SingleAsync(x => x.Id == inspectedId, ct);
            var pending = await readDb.DeliveryLots.AsNoTracking().SingleAsync(x => x.Id == pendingId, ct);
            var supplyRow = await readDb.SupplyRequestItems.AsNoTracking().SingleAsync(x => x.Id == supplyId, ct);
            Assert.Multiple(() =>
            {
                Assert.That(inspected.Status, Is.EqualTo(DeliveryLotStatus.Inspected));
                Assert.That(inspected.ReceivedQuantity, Is.EqualTo(10m));
                Assert.That(inspected.ReceivedAt, Is.EqualTo(inspectedAt));
                Assert.That(inspected.ReceivedBy, Is.EqualTo(inspector));
                Assert.That(inspected.ReturnedQuantity, Is.Null, "Legacy rejected quantity keeps an empty disposition.");
                Assert.That(pending.Status, Is.EqualTo(DeliveryLotStatus.Delivered));
                Assert.That(pending.ReceivedQuantity, Is.Null);
                Assert.That(supplyRow.DowngradedMemberPrice, Is.Null);
            });

            await using var transaction = await readDb.Database.BeginTransactionAsync(ct);
            var receivedCheck = Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() =>
                readDb.Database.ExecuteSqlInterpolatedAsync($"UPDATE DeliveryLots SET Status=4 WHERE Id={pendingId}"));
            Assert.That(receivedCheck!.Message, Does.Contain("CK_DeliveryLots_Received"));
            await transaction.RollbackAsync(ct);
            await using var second = await readDb.Database.BeginTransactionAsync(ct);
            var priceCheck = Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() =>
                readDb.Database.ExecuteSqlInterpolatedAsync($"UPDATE SupplyRequestItems SET DowngradedMemberPrice=13000 WHERE Id={supplyId}"));
            Assert.That(priceCheck!.Message, Does.Contain("CK_SupplyRequestItems_DowngradedMemberPrice"));
            await second.RollbackAsync(ct);
            Assert.That(readDb.Database.HasPendingModelChanges(), Is.False);
        }
        finally
        {
            db.ChangeTracker.Clear();
            await lease.MigrateAsync(ct);
        }
    }
}
