using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
[NonParallelizable]
public class DeliveryInformationMigrationIntegrationTests
{
    [Test]
    public async Task Upgrade_PreservesLegacyDeliveryAndRequiresExplicitInformation()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var options = HistoricalMigrationDatabase.CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await using var lease = await HistoricalMigrationDatabase.ResetAndMigrateAsync(db, "20261116143512_AddSupplementaryResponseInformation");
        var day = new DateOnly(2026, 11, 16);
        var now = new DateTimeOffset(2026, 11, 16, 8, 0, 0, TimeSpan.Zero);
        var lotId = Guid.NewGuid();
        try
        {
            var fruit = FruitType.Create("Delivery Test Fruit");
            var unit = Unit.Create("DI-UNIT", "Delivery Test Unit");
            var variety = Variety.Create(fruit.Id, "Delivery Test Variety");
            var orchardLegacyCode = "DI-ORCHARD".Trim().ToUpperInvariant();
            var orchard = MemberOrchard.Create("Delivery Test Orchard", "Test Address");
            var polygon = new GeometryFactory(new PrecisionModel(), 4326).CreatePolygon([
                new Coordinate(106.1, 10.1), new Coordinate(106.2, 10.1), new Coordinate(106.2, 10.2),
                new Coordinate(106.1, 10.2), new Coordinate(106.1, 10.1)]);
            var zoneLegacyCode = "DI-ZONE";
            var zone = Zone.Create(orchard.Id, "Delivery Test Zone", polygon);
            var lifecycle = VarietyLifecycle.Create(orchard.Id, variety.Id, day, 1).Value;
            var stage = lifecycle.AddLifecycleStage(10, "Production").Value;
            var seasonal = stage.AddSeasonalStage(10, "Harvest").Value;
            var season = CropSeason.Create(zone.Id, variety.Id, stage.Id, lifecycle.Id, seasonal.Id,
                "Delivery Test Season", day, baselineLifecycle: lifecycle, zone: zone).Value;
            var contract = OutputContract.Create("DI-CONTRACT", "Test Buyer", day, day.AddMonths(1)).Value;
            var item = contract.AddItem(fruit.Id, unit.Id, "Grade A", 100m, 1000m, day.AddDays(10)).Value;
            var request = OrchardSupplyRequest.Create(contract.Id, "DI-REQUEST").Value;
            var supply = request.AddItem(item.Id, 100m, "Grade A", day, day.AddDays(10)).Value;
            await HistoricalMigrationDatabase.InsertFruitAsync(db, fruit, "DI-FRUIT", ct);
            await HistoricalMigrationDatabase.InsertVarietyAsync(db, variety, "DI-VARIETY", ct);
            await HistoricalMigrationDatabase.InsertOrchardAsync(db, orchard, orchardLegacyCode, ct);
            await HistoricalMigrationDatabase.InsertZoneAsync(db, zone, zoneLegacyCode, ct);
            await Phase7SupplyChainPersistenceIntegrationTests.InsertLegacyContractAsync(db, contract, now);
            await db.AddRangeAsync([unit], ct);
            await db.SaveChangesAsync();
            // Raw SQL: the current model maps columns (ClosedAt, ClosureReason, MemberPurchasePrice) added after this historical migration.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO OrchardSupplyRequests (Id,OutputContractId,RequestCode,Status,CreatedAt)
                VALUES ({request.Id},{contract.Id},{request.RequestCode},{(int)request.Status},{now});
                INSERT INTO SupplyRequestItems (Id,OrchardSupplyRequestId,ContractItemId,QuantityNeeded,QualityCriteria,ResponseDeadline,DeliveryDeadline,CreatedAt)
                VALUES ({supply.Id},{request.Id},{item.Id},{supply.QuantityNeeded},{supply.QualityCriteria},{supply.ResponseDeadline},{supply.DeliveryDeadline},{now});
                """);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO VarietyLifecycles (Id,MemberOrchardId,VarietyId,Version,EffectiveDate,IsCurrent)
                VALUES ({lifecycle.Id},{orchard.Id},{variety.Id},{lifecycle.Version},{day},{lifecycle.IsCurrent});
                INSERT INTO LifecycleStages (Id,VarietyLifecycleId,StageOrder,StageName)
                VALUES ({stage.Id},{lifecycle.Id},{stage.StageOrder},{stage.StageName});
                INSERT INTO SeasonalStages (Id,LifecycleStageId,StageOrder,StageName)
                VALUES ({seasonal.Id},{stage.Id},{seasonal.StageOrder},{seasonal.StageName});
                INSERT INTO CropSeasons (Id,ZoneId,VarietyId,CurrentLifecycleStageId,BaselineLifecycleId,
                    InitialSeasonalStageId,SeasonName,StartDate,Status)
                VALUES ({season.Id},{zone.Id},{variety.Id},{stage.Id},{lifecycle.Id},
                    {seasonal.Id},{season.SeasonName},{day},{season.Status.ToString()});
                INSERT INTO DeliveryLots (Id,LotCode,MemberOrchardId,SupplyRequestItemId,CropSeasonId,ZoneId,
                    DeliveryDate,DeliveredQuantity,DeliveredAt,Status,CreatedAt)
                VALUES ({lotId},{"DI-LEGACY"},{orchard.Id},{supply.Id},{season.Id},{zone.Id},{day},{10m},{now},{1},{now});
                """, ct);
            await lease.MigrateAsync(ct);
            await using var readDb = new ApplicationDbContext(options);
            var lot = await readDb.DeliveryLots.AsNoTracking().SingleAsync(x => x.Id == lotId);
            var defaults = await readDb.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM sys.default_constraints dc
                INNER JOIN sys.columns c ON c.object_id=dc.parent_object_id AND c.column_id=dc.parent_column_id
                WHERE dc.parent_object_id=OBJECT_ID(N'[dbo].[DeliveryLots]') AND c.name=N'DeliveryInformation'
                """).SingleAsync();
            Assert.Multiple(() =>
            {
                Assert.That(lot.DeliveryInformation, Is.EqualTo("N/A - Migrated Baseline"));
                Assert.That(lot.MemberOrchardId, Is.EqualTo(orchard.Id));
                Assert.That(lot.SupplyRequestItemId, Is.EqualTo(supply.Id));
                Assert.That(lot.DeliveredQuantity, Is.EqualTo(10m));
                Assert.That(lot.AcceptedQuantity, Is.Null);
                Assert.That(lot.RowVersion, Has.Length.EqualTo(8));
                Assert.That(defaults, Is.Zero);
            });
            var allocation = ContractAllocation.Create(orchard.Id, supply.Id, 50m, day).Value;
            var created = DeliveryLot.Create("DI-NEW", orchard.Id, supply.Id, season.Id, zone.Id, day, 5m, now,
                season, zone, contract, supply, item, "Orchard collection point", allocation);
            Assert.That(created.IsSuccess, Is.True);
            readDb.DeliveryLots.Add(created.Value);
            await readDb.SaveChangesAsync();
            await using var verifyDb = new ApplicationDbContext(options);
            var persisted = await verifyDb.DeliveryLots.AsNoTracking().SingleAsync(x => x.Id == created.Value.Id);
            Assert.That(persisted.DeliveryInformation, Is.EqualTo("Orchard collection point"));
            await using var transaction = await verifyDb.Database.BeginTransactionAsync();
            var error = Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() =>
                verifyDb.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO DeliveryLots (Id,LotCode,MemberOrchardId,SupplyRequestItemId,CropSeasonId,ZoneId,
                        DeliveryDate,DeliveredQuantity,DeliveredAt,Status,CreatedAt)
                    VALUES ({Guid.NewGuid()},{"DI-MISSING"},{orchard.Id},{supply.Id},{season.Id},{zone.Id},{day},{5m},{now},{1},{now});
                    """));
            Assert.That(error!.Number, Is.EqualTo(515));
            await transaction.RollbackAsync();
            Assert.That(db.Database.HasPendingModelChanges(), Is.False);
        }
        finally
        {
            db.ChangeTracker.Clear();
            await lease.MigrateAsync(ct);
        }
    }
}
