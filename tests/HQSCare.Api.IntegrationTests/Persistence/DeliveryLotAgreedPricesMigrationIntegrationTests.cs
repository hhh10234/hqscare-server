using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;
using NetTopologySuite.Geometries;

namespace HQSCare.Api.IntegrationTests.Persistence;

// AMENDMENT-v0.10 §1 migration: a lot recorded before the prices were kept on it gets the ones the settlement used until then.
[TestFixture]
[NonParallelizable]
public class DeliveryLotAgreedPricesMigrationIntegrationTests
{
    private const string PreviousMigration = "20261228042143_MergeVietGapSupplyPlanningModel";

    [Test]
    public async Task Upgrade_FillsLotPricesFromTheCommitmentElseTheItem()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var options = HistoricalMigrationDatabase.CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await using var lease = await HistoricalMigrationDatabase.ResetAndMigrateAsync(db);
        var day = new DateOnly(2026, 12, 10);
        var now = new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);
        try
        {
            var fruit = FruitType.Create("Agreed Price Fruit");
            var unit = Unit.Create("AP-UNIT", "Agreed Price Unit");
            var variety = Variety.Create(fruit.Id, "Agreed Price Variety");
            var orchard = MemberOrchard.Create("Agreed Price Orchard", "Test Address");
            var polygon = new GeometryFactory(new PrecisionModel(), 4326).CreatePolygon([
                new Coordinate(106.1, 10.1), new Coordinate(106.2, 10.1), new Coordinate(106.2, 10.2),
                new Coordinate(106.1, 10.2), new Coordinate(106.1, 10.1)]);
            var zone = Zone.Create(orchard.Id, "Agreed Price Zone", polygon);
            await db.AddRangeAsync([fruit, variety, orchard, zone, unit], ct);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = "AP_ORCHARD";
            db.Entry(fruit).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize("AP_FRUIT");
            db.Entry(variety).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize("AP_VARIETY");
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = "AP_ZONE";
#endif
            var lifecycle = VarietyLifecycle.Create(orchard.Id, variety.Id, day, 1).Value;
            var stage = lifecycle.AddLifecycleStage(10, "Production").Value;
            var seasonal = stage.AddSeasonalStage(10, "Harvest").Value;
            db.VarietyLifecycles.Add(lifecycle);
            await db.SaveChangesAsync(ct);
            var season = CropSeason.Create(zone.Id, variety.Id, stage.Id, lifecycle.Id, seasonal.Id,
                "Agreed Price Season", day, baselineLifecycle: lifecycle, zone: zone).Value;
            var contract = OutputContract.Create("AP-CONTRACT", "Test Buyer", day, day.AddMonths(1)).Value;
            var item = contract.AddItem(fruit.Id, unit.Id, "Grade A", 100m, 1000m, day.AddDays(10)).Value;
            var request = OrchardSupplyRequest.Create(contract.Id, "AP-REQUEST").Value;
            var committed = request.AddItem(item.Id, 50m, "Grade A", day.AddDays(3), day.AddDays(10), 12_000m, 4_000m, 300m).Value;
            var allocatedOnly = request.AddItem(item.Id, 50m, "Grade A", day.AddDays(3), day.AddDays(10), 9_000m).Value;
            request.Publish(day);
            var commitment = OutputCommitment.Create(orchard.Id, committed.Id, 20m, day, now, day.AddDays(3),
                terms: new CommitmentTerms(1, "Grade A", 11_000m, 500m)).Value;
            var first = Lot("AP-1", committed);
            var second = Lot("AP-2", allocatedOnly);
            await db.AddRangeAsync([season, contract, request, commitment, first, second], ct);
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();

            await lease.MigrateAsync(ct, PreviousMigration);
            await lease.MigrateAsync(ct);

            await using var readDb = new ApplicationDbContext(options);
            var lots = await readDb.DeliveryLots.AsNoTracking().OrderBy(l => l.LotCode).ToListAsync(ct);
            Assert.That(lots.Select(l => (l.AgreedMemberPurchasePrice, l.AgreedDowngradedPrice, l.AgreedServiceFeePerUnit)),
                Is.EqualTo(((decimal?, decimal?, decimal)[])[(11_000m, 4_000m, 500m), (9_000m, null, 0m)]));

            DeliveryLot Lot(string code, SupplyRequestItem supply) => DeliveryLot.Create(code, orchard.Id, supply.Id, season.Id, zone.Id, day, 5m, now, season, zone,
                contract, supply, item, "Collection point", ContractAllocation.Create(orchard.Id, supply.Id, 20m, day).Value).Value;
        }
        finally
        {
            db.ChangeTracker.Clear();
            await lease.MigrateAsync(ct);
        }
    }
}
