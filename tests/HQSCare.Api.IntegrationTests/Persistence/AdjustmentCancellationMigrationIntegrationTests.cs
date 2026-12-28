using HQSCare.Api.IntegrationTests.Common;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

// AMENDMENT-v0.10 §4 migration: requests left pending by an ended contract or a withdrawn commitment are closed, the others still wait.
[TestFixture]
[NonParallelizable]
public class AdjustmentCancellationMigrationIntegrationTests
{
    private const string PreviousMigration = "20261228175709_AddDeliveryLotAgreedPrices";

    [Test]
    public async Task Upgrade_ClosesOnlyTheRequestsNobodyCanDecide()
    {
        var ct = TestContext.CurrentContext.CancellationToken;
        var options = HistoricalMigrationDatabase.CreateOptions();
        await using var db = new ApplicationDbContext(options);
        await using var lease = await HistoricalMigrationDatabase.ResetAndMigrateAsync(db);
        var day = new DateOnly(2026, 12, 10);
        var now = new DateTimeOffset(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);
        try
        {
            var fruit = FruitType.Create("Adjustment Fruit");
            var unit = Unit.Create("AC-UNIT", "Adjustment Unit");
            var orchard = MemberOrchard.Create("Adjustment Orchard", "Test Address");
            await db.AddRangeAsync([fruit, unit, orchard], ct);
#if !NAME_KEY_DROP
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = "AC_ORCHARD";
            db.Entry(fruit).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize("AC_FRUIT");
#endif
            await db.SaveChangesAsync(ct);
            var open = await SeedAsync("OPEN");
            var withdrawn = await SeedAsync("WITHDRAWN");
            var ended = await SeedAsync("ENDED");
            await db.OutputCommitments.IgnoreQueryFilters().Where(c => c.Id == withdrawn.CommitmentId)
                .ExecuteUpdateAsync(u => u.SetProperty(c => c.DeletedAt, now), ct);
            var closed = await db.OutputContracts.Include(c => c.ContractItems).SingleAsync(c => c.Id == ended.ContractId, ct);
            Assert.That(closed.CloseShort(day, "The buyer stopped", false, null, now).IsSuccess, Is.True);
            await db.SaveChangesAsync(ct);
            db.ChangeTracker.Clear();

            await lease.MigrateAsync(ct, PreviousMigration);
            await lease.MigrateAsync(ct);
            Assert.That(await StatusesAsync(), Is.EqualTo([CommitmentAdjustmentStatus.Pending, CommitmentAdjustmentStatus.Cancelled, CommitmentAdjustmentStatus.Cancelled]));

            await lease.MigrateAsync(ct, PreviousMigration);
            Assert.That(await StatusesAsync(), Is.EqualTo([CommitmentAdjustmentStatus.Pending, CommitmentAdjustmentStatus.Rejected, CommitmentAdjustmentStatus.Rejected]));

            async Task<(Guid ContractId, Guid CommitmentId, Guid RequestId)> SeedAsync(string code)
            {
                var contract = OutputContract.Create($"AC-{code}", "Test Buyer", day, day.AddMonths(1)).Value;
                var item = contract.AddItem(fruit.Id, unit.Id, "Grade A", 100m, 1000m, day.AddDays(10)).Value;
                var request = OrchardSupplyRequest.Create(contract.Id, $"AC-R-{code}").Value;
                var supply = request.AddItem(item.Id, 50m, "Grade A", day.AddDays(3), day.AddDays(10), 9_000m).Value;
                request.Publish(day);
                var commitment = OutputCommitment.Create(orchard.Id, supply.Id, 20m, day, now, day.AddDays(3)).Value;
                var adjustment = CommitmentAdjustmentRequest.Create(commitment.Id, 20m, 10m, 0m, "Storm").Value;
                await db.AddRangeAsync([contract, request, commitment, adjustment], ct);
                await db.SaveChangesAsync(ct);
                return (contract.Id, commitment.Id, adjustment.Id);
            }

            async Task<CommitmentAdjustmentStatus[]> StatusesAsync()
            {
                await using var readDb = new ApplicationDbContext(options);
                var rows = await readDb.CommitmentAdjustmentRequests.AsNoTracking().ToDictionaryAsync(r => r.Id, r => r.Status, ct);
                return [rows[open.RequestId], rows[withdrawn.RequestId], rows[ended.RequestId]];
            }
        }
        finally
        {
            db.ChangeTracker.Clear();
            await lease.MigrateAsync(ct);
        }
    }
}
