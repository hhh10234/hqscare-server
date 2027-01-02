using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

// Harvest grades are removed; what was harvested, discarded, sold and published stays as it was.
[TestFixture]
[NonParallelizable]
public class HarvestGradeRemovalMigrationTests
{
    private const string PreviousMigration = "20261228183930_AddCommitmentAdjustmentCancellation";

    [Test]
    public async Task Upgrade_DropsGradesAndKeepsHarvestRevenueAndSummaryTotals()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var options = HistoricalMigrationDatabase.CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await using var lease = await HistoricalMigrationDatabase.ResetAndMigrateAsync(db, PreviousMigration);
        Guid fruit = Guid.NewGuid(), variety = Guid.NewGuid(), orchard = Guid.NewGuid(), grade = Guid.NewGuid();
        Guid season = Guid.NewGuid(), zone = Guid.NewGuid(), record = Guid.NewGuid(), summary = Guid.NewGuid();

        // Only the harvest rows matter here, so their season, zone, unit and user are left out.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO FruitTypes (Id, Code, Name) VALUES ({fruit}, 'HGR-F', N'Fruit');
            INSERT INTO Varieties (Id, FruitTypeId, Code, Name) VALUES ({variety}, {fruit}, 'HGR-V', N'Variety');
            INSERT INTO MemberOrchards (Id, OrchardCode, OrchardName, Address) VALUES ({orchard}, 'HGR-O', N'Orchard', N'Address');
            INSERT INTO HarvestGrades (Id, MemberOrchardId, VarietyId, GradeName, GradeOrder, Status)
                VALUES ({grade}, {orchard}, {variety}, N'Loại 1', 1, 'Active');
            ALTER TABLE HarvestRecords NOCHECK CONSTRAINT ALL;
            ALTER TABLE RevenueTransactions NOCHECK CONSTRAINT ALL;
            ALTER TABLE SeasonProductionSummaries NOCHECK CONSTRAINT ALL;
            INSERT INTO HarvestRecords (Id, CropSeasonId, ZoneId, MeasurementUnitId, HarvestDate, EnteredQuantity, TotalHarvestedQuantity, EstimatedDiscardedQuantity)
                VALUES ({record}, {season}, {zone}, NEWID(), '2026-12-01', 1, 100, 10);
            INSERT INTO HarvestGradeQuantities (Id, HarvestRecordId, HarvestGradeId, Quantity) VALUES (NEWID(), {record}, {grade}, 80);
            INSERT INTO RevenueTransactions (Id, CropSeasonId, ZoneId, Source, HarvestGradeId, Quantity, Amount, TransactionDate)
                VALUES (NEWID(), {season}, {zone}, 'Retail', {grade}, 80, 1000, '2026-12-02');
            INSERT INTO SeasonProductionSummaries (Id, CropSeasonId, TotalYield, PublicationDate, PublishedAt, PublishedByUserId)
                VALUES ({summary}, {season}, 100, '2026-12-03', '2026-12-03T08:00:00+07:00', NEWID());
            INSERT INTO SeasonProductionSummaryGrades (Id, SeasonProductionSummaryId, HarvestGradeId, GradeName, Quantity)
                VALUES (NEWID(), {summary}, {grade}, N'Loại 1', 80);
            """, ct);

        await lease.MigrateAsync(ct);

        await using var after = new ApplicationDbContext(options);
        var harvest = await after.HarvestRecords.AsNoTracking().SingleAsync(ct);
        var revenue = await after.RevenueTransactions.AsNoTracking().SingleAsync(ct);
        var published = await after.SeasonProductionSummaries.AsNoTracking().SingleAsync(ct);
        var gradeTables = await after.Database.SqlQuery<int>($"SELECT COUNT(*) AS [Value] FROM sys.tables WHERE name LIKE '%Grade%'").SingleAsync(ct);
        Assert.Multiple(() =>
        {
            Assert.That((harvest.TotalHarvestedQuantity, harvest.EstimatedDiscardedQuantity), Is.EqualTo((100m, (decimal?)10m)));
            Assert.That((revenue.Quantity, revenue.Amount), Is.EqualTo(((decimal?)80m, 1000m)));
            Assert.That(published.TotalYield, Is.EqualTo(100m));
            Assert.That(gradeTables, Is.Zero);
        });
    }
}
