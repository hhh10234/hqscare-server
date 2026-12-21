using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

// AMENDMENT-v0.6 §9: existing items start at terms version 1; only active commitments get the accepted-terms snapshot.
[TestFixture]
[NonParallelizable]
public class SupplyRequestTermsVersionMigrationIntegrationTests
{
    private const string PreviousMigration = "20261207082625_MergeVietGapGovernanceAfterDevelop";

    [Test]
    public async Task Upgrade_SnapshotsActiveCommitmentsOnly()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var options = HistoricalMigrationDatabase.CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await using var lease = await HistoricalMigrationDatabase.ResetAndMigrateAsync(db, PreviousMigration);
        var day = new DateOnly(2026, 12, 10);
        var now = new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);
        try
        {
            var fruit = FruitType.Create("Terms Version Fruit");
            var unit = Unit.Create("TV-UNIT", "Terms Version Unit");
            var orchard = MemberOrchard.Create("Terms Version Orchard", "Test Address");
            var contract = OutputContract.Create("TV-CONTRACT", "Test Buyer", day, day.AddMonths(1)).Value;
            var contractItem = contract.AddItem(fruit.Id, unit.Id, "Grade A", 100m, 1000m, day.AddDays(10)).Value;
            // Catalog tables still carry their legacy codes at the previous migration.
            await HistoricalMigrationDatabase.InsertFruitAsync(db, fruit, "TV-FRUIT", ct);
            await HistoricalMigrationDatabase.InsertOrchardAsync(db, orchard, "TV-ORCHARD", ct);
            await Phase7SupplyChainPersistenceIntegrationTests.InsertLegacyContractAsync(db, contract, now);
            await db.AddRangeAsync([unit], ct);
            await db.SaveChangesAsync(ct);
            var requestId = Guid.NewGuid();
            var itemId = Guid.NewGuid();
            var activeId = Guid.NewGuid();
            var withdrawnId = Guid.NewGuid();
            // Raw SQL: the current model maps the terms columns this migration adds.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO OrchardSupplyRequests (Id,OutputContractId,RequestCode,Status,PublishedDate,CreatedAt)
                VALUES ({requestId},{contract.Id},{"TV-REQUEST"},{1},{day},{now});
                INSERT INTO SupplyRequestItems (Id,OrchardSupplyRequestId,ContractItemId,QuantityNeeded,QualityCriteria,
                    ResponseDeadline,DeliveryDeadline,MemberPurchasePrice,CreatedAt)
                VALUES ({itemId},{requestId},{contractItem.Id},{50m},{"Grade A, Brix >= 10"},{day.AddDays(3)},{day.AddDays(10)},{12_000.5m},{now});
                INSERT INTO OutputCommitments (Id,MemberOrchardId,SupplyRequestItemId,CommittedQuantity,CommitmentDate,CommittedAt,DeletedAt,CreatedAt)
                VALUES ({withdrawnId},{orchard.Id},{itemId},{5m},{day},{now},{now},{now}),
                       ({activeId},{orchard.Id},{itemId},{8m},{day},{now},NULL,{now});
                """, ct);

            await lease.MigrateAsync(ct);

            await using var readDb = new ApplicationDbContext(options);
            var item = await readDb.SupplyRequestItems.AsNoTracking().SingleAsync(x => x.Id == itemId, ct);
            var active = await readDb.OutputCommitments.AsNoTracking().SingleAsync(x => x.Id == activeId, ct);
            var withdrawn = await readDb.OutputCommitments.AsNoTracking().SingleAsync(x => x.Id == withdrawnId, ct);
            Assert.Multiple(() =>
            {
                Assert.That(item.TermsVersion, Is.EqualTo(1));
                Assert.That(active.AcceptedTermsVersion, Is.EqualTo(1));
                Assert.That(active.AcceptedQualityCriteria, Is.EqualTo("Grade A, Brix >= 10"));
                Assert.That(active.AcceptedMemberPurchasePrice, Is.EqualTo(12_000.5m));
                Assert.That(withdrawn.AcceptedTermsVersion, Is.EqualTo(1));
                Assert.That(withdrawn.AcceptedQualityCriteria, Is.Null);
                Assert.That(withdrawn.AcceptedMemberPurchasePrice, Is.Null);
            });

            await using var transaction = await readDb.Database.BeginTransactionAsync(ct);
            var itemCheck = Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() =>
                readDb.Database.ExecuteSqlInterpolatedAsync($"UPDATE SupplyRequestItems SET TermsVersion=0 WHERE Id={itemId}"));
            Assert.That(itemCheck!.Message, Does.Contain("CK_SupplyRequestItems_TermsVersion"));
            await transaction.RollbackAsync(ct);
            await using var second = await readDb.Database.BeginTransactionAsync(ct);
            var commitmentCheck = Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() =>
                readDb.Database.ExecuteSqlInterpolatedAsync($"UPDATE OutputCommitments SET AcceptedTermsVersion=0 WHERE Id={activeId}"));
            Assert.That(commitmentCheck!.Message, Does.Contain("CK_OutputCommitments_AcceptedTermsVersion"));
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
