using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Models;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
[NonParallelizable]
public class Fe02MigrationUpgradeIntegrationTests
{
    private sealed class UpgradeFactory : CustomWebApplicationFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureServices(services => services.RemoveAll<IHostedService>());
        }
    }

    [Test]
    public async Task Upgrade_ResponseInformation_PreservesLegacyAndRequiresExplicitNewContent()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer(CustomWebApplicationFactory.GetIntegrationConnectionString(), sql => sql.UseNetTopologySuite())
            .Options;
        await using var db = new ApplicationDbContext(options);
        CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(db.Database.GetConnectionString()!);
        var migrator = db.GetService<IMigrator>();
        var day = new DateOnly(2026, 11, 16);
        var now = new DateTimeOffset(2026, 11, 16, 8, 0, 0, TimeSpan.Zero);
        var legacyId = Guid.NewGuid();
        try
        {
            await Phase7SupplyChainPersistenceIntegrationTests.ResetAndMigrateToAsync(
                db, "20261116022135_AddFe02TechnicalLedgers");
            var fruit = FruitType.Create("Information Test Fruit");
            var unit = Unit.Create("INFO-UNIT", "Information Test Unit");
            var orchardLegacyCode = "INFO-ORCHARD".Trim().ToUpperInvariant();
            var orchard = MemberOrchard.Create("Information Test Orchard", "Test Address");
            var created = OutputContract.Create("INFO-CONTRACT", "Legacy Buyer", day, day.AddMonths(1));
            Assert.That(created.IsSuccess, Is.True);
            var contract = created.Value;
            var item = contract.AddItem(fruit.Id, unit.Id, "Grade A", 100m, 1000m, day.AddDays(10));
            Assert.That(item.IsSuccess, Is.True);
            await db.AddRangeAsync(fruit, unit, orchard);
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;
            db.Entry(fruit).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize("INFO-FRUIT");
            await Phase7SupplyChainPersistenceIntegrationTests.InsertLegacyContractAsync(db, contract, now);
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO SupplementaryRequests
                    (Id,ContractItemId,MemberOrchardId,AdditionalQuantity,RequestDate,DeliveryDeadline,Status,Notes,CreatedAt)
                VALUES ({legacyId},{item.Value.Id},{orchard.Id},{10m},{day},{day.AddDays(5)},{1},{"Legacy note"},{now});
                """);
            await migrator.MigrateAsync();

            await using var readDb = new ApplicationDbContext(options);
            var legacy = await readDb.SupplementaryRequests.AsNoTracking().SingleAsync(x => x.Id == legacyId);
            var defaultCount = await readDb.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS [Value] FROM sys.default_constraints dc
                INNER JOIN sys.columns c ON c.object_id=dc.parent_object_id AND c.column_id=dc.parent_column_id
                WHERE dc.parent_object_id=OBJECT_ID(N'[dbo].[SupplementaryRequests]') AND c.name=N'ResponseInformation'
                """).SingleAsync();
            Assert.Multiple(() =>
            {
                Assert.That(legacy.ResponseInformation, Is.EqualTo("N/A - Migrated Baseline"));
                Assert.That(legacy.ContractItemId, Is.EqualTo(item.Value.Id));
                Assert.That(legacy.MemberOrchardId, Is.EqualTo(orchard.Id));
                Assert.That(legacy.AdditionalQuantity, Is.EqualTo(10m));
                Assert.That(legacy.Notes, Is.EqualTo("Legacy note"));
                Assert.That(defaultCount, Is.Zero);
            });
            var added = SupplementaryRequest.Create(item.Value.Id, orchard.Id, 5m, day, day.AddDays(5), 0m, 100m,
                "Arrange replacement delivery");
            Assert.That(added.IsSuccess, Is.True);
            readDb.SupplementaryRequests.Add(added.Value);
            await readDb.SaveChangesAsync();
            await using var verifyDb = new ApplicationDbContext(options);
            var persisted = await verifyDb.SupplementaryRequests.AsNoTracking().SingleAsync(x => x.Id == added.Value.Id);
            Assert.That(persisted.ResponseInformation, Is.EqualTo("Arrange replacement delivery"));
            await using var transaction = await verifyDb.Database.BeginTransactionAsync();
            var exception = Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() =>
                verifyDb.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO SupplementaryRequests
                        (Id,ContractItemId,MemberOrchardId,AdditionalQuantity,RequestDate,DeliveryDeadline,Status,CreatedAt)
                    VALUES ({Guid.NewGuid()},{item.Value.Id},{orchard.Id},{5m},{day},{day.AddDays(5)},{1},{now});
                    """));
            Assert.That(exception!.Number, Is.EqualTo(515));
            await transaction.RollbackAsync();
        }
        finally
        {
            db.ChangeTracker.Clear();
            await migrator.MigrateAsync();
        }
    }

    [Test]
    public async Task Upgrade_SeededBaseline_PreservesBusinessRowsAndAddsConcurrency()
    {
        await using var factory = new UpgradeFactory();
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        CustomWebApplicationFactory.AssertSafeIntegrationTestDatabase(db.Database.GetConnectionString()!);
        var migrator = db.GetService<IMigrator>();
        var now = new DateTimeOffset(2026, 11, 9, 8, 0, 0, TimeSpan.Zero);
        var day = new DateOnly(2026, 11, 9);
        var contractId = Guid.NewGuid();
        var itemId = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var supplyItemId = Guid.NewGuid();
        var commitmentId = Guid.NewGuid();
        var allocationId = Guid.NewGuid();
        try
        {
            // Rebuild only the allowlisted test database: no downgrade through the new migration's Down.
            await Phase7SupplyChainPersistenceIntegrationTests.ResetAndMigrateToAsync(
                db, "20261109102616_AddDurableSecurityOperationAudit");
            var fruit = FruitType.Create("Upgrade Test Fruit");
            var unit = Unit.Create("UPGRADE-UNIT", "Upgrade Test Unit");
            var orchardLegacyCode = "UPGRADE-ORCHARD".Trim().ToUpperInvariant();
            var orchard = MemberOrchard.Create("Upgrade Test Orchard", "Test Address");
            await db.AddRangeAsync(fruit, unit, orchard);
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;
            db.Entry(fruit).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize("UPGRADE-FRUIT");
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO OutputContracts (Id,ContractCode,BuyerName,SigningDate,ExpiryDate,Status,Notes,CreatedAt)
                VALUES ({contractId},{"UPGRADE-CONTRACT"},{"Legacy Buyer"},{day},{day.AddMonths(1)},{0},{"Legacy contract note"},{now});
                INSERT INTO ContractItems (Id,OutputContractId,FruitTypeId,QualityCriteria,RequiredQuantity,
                    QuantityDeliveredToBuyer,AgreedUnitPrice,UnitId,DeliveryDeadline,CreatedAt)
                VALUES ({itemId},{contractId},{fruit.Id},{"Legacy grade"},{100m},{0m},{12500m},{unit.Id},{day.AddDays(10)},{now});
                INSERT INTO OrchardSupplyRequests (Id,OutputContractId,RequestCode,Status,PublishedDate,Notes,CreatedAt)
                VALUES ({requestId},{contractId},{"UPGRADE-REQUEST"},{1},{day},{"Legacy request note"},{now});
                INSERT INTO SupplyRequestItems (Id,OrchardSupplyRequestId,ContractItemId,QuantityNeeded,QualityCriteria,
                    ResponseDeadline,DeliveryDeadline,CreatedAt)
                VALUES ({supplyItemId},{requestId},{itemId},{100m},{"Legacy grade"},{day.AddDays(5)},{day.AddDays(10)},{now});
                INSERT INTO OutputCommitments (Id,MemberOrchardId,SupplyRequestItemId,CommittedQuantity,
                    CommitmentDate,CommittedAt,Notes,CreatedAt)
                VALUES ({commitmentId},{orchard.Id},{supplyItemId},{20m},{day},{now},{"Legacy commitment note"},{now});
                INSERT INTO ContractAllocations (Id,MemberOrchardId,SupplyRequestItemId,AllocatedQuantity,AllocationDate,Notes,CreatedAt)
                VALUES ({allocationId},{orchard.Id},{supplyItemId},{15m},{day},{"Legacy allocation note"},{now});
                """);
            await migrator.MigrateAsync("20261115155143_AddFe02ConcurrencyAndCommitmentWithdrawal");

            using var read = factory.Services.CreateScope();
            var readDb = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            // Project legacy columns only: this schema predates the completion columns of the current model.
            var contract = await readDb.OutputContracts.AsNoTracking().Where(x => x.Id == contractId)
                .Select(x => new { x.BuyerName, x.Notes, x.SigningDate, x.RowVersion }).SingleAsync();
            var item = await readDb.ContractItems.AsNoTracking().SingleAsync(x => x.Id == itemId);
            var request = await readDb.OrchardSupplyRequests.AsNoTracking().SingleAsync(x => x.Id == requestId);
            var commitment = await readDb.OutputCommitments.AsNoTracking().SingleAsync(x => x.Id == commitmentId);
            var allocation = await readDb.ContractAllocations.AsNoTracking().SingleAsync(x => x.Id == allocationId);
            Assert.Multiple(() =>
            {
                Assert.That(contract.BuyerName, Is.EqualTo("Legacy Buyer"));
                Assert.That(contract.Notes, Is.EqualTo("Legacy contract note"));
                Assert.That(contract.SigningDate, Is.EqualTo(day));
                Assert.That(item.RequiredQuantity, Is.EqualTo(100m));
                Assert.That(item.AgreedUnitPrice, Is.EqualTo(12500m));
                Assert.That(item.OutputContractId, Is.EqualTo(contractId));
                Assert.That(request.OutputContractId, Is.EqualTo(contractId));
                Assert.That(request.PublishedDate, Is.EqualTo(day));
                Assert.That(request.Notes, Is.EqualTo("Legacy request note"));
                Assert.That(commitment.CommittedQuantity, Is.EqualTo(20m));
                Assert.That(commitment.DeletedAt, Is.Null);
                Assert.That(commitment.CommitmentDate, Is.EqualTo(day));
                Assert.That(commitment.CommittedAt, Is.EqualTo(now));
                Assert.That(commitment.Notes, Is.EqualTo("Legacy commitment note"));
                Assert.That(commitment.SupplyRequestItemId, Is.EqualTo(supplyItemId));
                Assert.That(allocation.AllocatedQuantity, Is.EqualTo(15m));
                Assert.That(allocation.Notes, Is.EqualTo("Legacy allocation note"));
                Assert.That(contract.RowVersion, Has.Length.EqualTo(8));
                Assert.That(request.RowVersion, Has.Length.EqualTo(8));
                Assert.That(commitment.RowVersion, Has.Length.EqualTo(8));
                Assert.That(allocation.RowVersion, Has.Length.EqualTo(8));
                Assert.That(contract.RowVersion, Is.Not.EqualTo(commitment.RowVersion));
            });
            var duplicateResult = OutputCommitment.Create(orchard.Id, supplyItemId, 10m, day, now, day.AddDays(5));
            Assert.That(duplicateResult.IsSuccess, Is.True);
            readDb.OutputCommitments.Add(duplicateResult.Value);
            Assert.ThrowsAsync<DbUpdateException>(() => readDb.SaveChangesAsync());
        }
        finally
        {
            db.ChangeTracker.Clear();
            await migrator.MigrateAsync();
        }
        Assert.That(await db.Database.GetPendingMigrationsAsync(), Is.Empty);
    }
}
