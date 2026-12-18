using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
#if !NAME_KEY_DROP
using HQSCare.Application.Common.Helpers;
#endif
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using HQSCare.Infrastructure.Persistence.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public class Fe02SchemaIntegrationTests
{
    private static readonly DateOnly _today = new(2026, 11, 20);
    private static readonly DateTimeOffset _now = new(2026, 11, 20, 8, 0, 0, TimeSpan.Zero);
    private static readonly Type[] _versionedTypes =
    [
        typeof(OutputContract), typeof(OrchardSupplyRequest), typeof(DeliveryLot),
        typeof(OutputCommitment), typeof(ContractAllocation)
    ];
    private CustomWebApplicationFactory _factory = null!;

    [SetUp]
    public void SetUp() => _factory = new CustomWebApplicationFactory();

    [TearDown]
    public async Task TearDownAsync() => await _factory.DisposeAsync();

    [Test]
    public async Task Schema_Metadata_MatchesApprovedConcurrencyDelta()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        foreach (var type in _versionedTypes)
        {
            var entity = db.Model.FindEntityType(type)!;
            var property = entity.FindProperty("RowVersion")!;
            Assert.Multiple(() =>
            {
                Assert.That(property.IsConcurrencyToken, Is.True, type.Name);
                Assert.That(property.ValueGenerated, Is.EqualTo(ValueGenerated.OnAddOrUpdate), type.Name);
                Assert.That(property.IsNullable, Is.False, type.Name);
                Assert.That(property.GetColumnType(), Is.EqualTo("rowversion"), type.Name);
            });
        }
        var commitment = db.Model.FindEntityType(typeof(OutputCommitment))!;
        var activeIndex = commitment.GetIndexes().Single(x => x.GetDatabaseName() == "UX_OutputCommitments_ActivePair");
        Assert.Multiple(() =>
        {
            Assert.That(activeIndex.IsUnique, Is.True);
            Assert.That(activeIndex.GetFilter(), Is.EqualTo("[DeletedAt] IS NULL"));
            Assert.That(commitment.FindProperty("DeletedAt")!.IsNullable, Is.True);
            Assert.That(commitment.FindProperty("IsDeleted"), Is.Null);
            Assert.That(commitment.GetDeclaredQueryFilters(), Is.Empty);
        });
        var columnCount = await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS [Value] FROM sys.columns c
            JOIN sys.tables t ON t.object_id=c.object_id
            WHERE t.name IN ('OutputContracts','OrchardSupplyRequests','DeliveryLots','OutputCommitments','ContractAllocations')
              AND c.name='RowVersion' AND TYPE_NAME(c.system_type_id)='timestamp'
              AND c.max_length=8 AND c.is_nullable=0
            """).SingleAsync();
        Assert.That(columnCount, Is.EqualTo(5));
        var deletedAtCount = await db.Database.SqlQuery<int>($"""
            SELECT COUNT(*) AS [Value] FROM sys.columns
            WHERE object_id=OBJECT_ID('dbo.OutputCommitments') AND name='DeletedAt'
              AND TYPE_NAME(system_type_id)='datetimeoffset' AND is_nullable=1
            """).SingleAsync();
        Assert.That(deletedAtCount, Is.EqualTo(1));
        var filter = await db.Database.SqlQuery<string>($"""
            SELECT filter_definition AS [Value] FROM sys.indexes
            WHERE object_id=OBJECT_ID('dbo.OutputCommitments') AND name='UX_OutputCommitments_ActivePair' AND is_unique=1
            """).SingleAsync();
        Assert.That(filter, Does.Contain("[DeletedAt] IS NULL"));
    }

    [Test]
    public async Task ActivePair_RejectsDuplicateAndAllowsNewRecordAfterWithdrawal()
    {
        var id = await SeedCommitmentAsync();
        Guid secondId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var old = await db.OutputCommitments.SingleAsync(x => x.Id == id);
            var duplicate = NewCommitment(old.MemberOrchardId, old.SupplyRequestItemId, 15m);
            db.OutputCommitments.Add(duplicate);
            Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            db.Entry(duplicate).State = EntityState.Detached;
            // Simulates historical withdrawn data; this is not a substitute for the UC025 domain method.
            db.Entry(old).Property(x => x.DeletedAt).CurrentValue = _now;
            await db.SaveChangesAsync();
            var next = NewCommitment(old.MemberOrchardId, old.SupplyRequestItemId, 15m);
            db.OutputCommitments.Add(next);
            await db.SaveChangesAsync();
            secondId = next.Id;
        }
        using var read = _factory.Services.CreateScope();
        var readDb = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rows = await readDb.OutputCommitments.AsNoTracking().Where(x => x.Id == id || x.Id == secondId).ToListAsync();
        Assert.Multiple(() =>
        {
            Assert.That(rows, Has.Count.EqualTo(2));
            Assert.That(rows.Single(x => x.Id == id).DeletedAt, Is.EqualTo(_now));
            Assert.That(rows.Single(x => x.Id == id).CommittedQuantity, Is.EqualTo(20m));
            Assert.That(rows.Single(x => x.Id == secondId).CommittedQuantity, Is.EqualTo(15m));
            Assert.That(rows.Count(x => x.DeletedAt == null), Is.EqualTo(1));
            Assert.That(rows.All(x => x.RowVersion.Length == 8), Is.True);
        });
    }

    [Test]
    public async Task Commitment_StaleScope_ReturnsConcurrencyConflict()
    {
        var id = await SeedCommitmentAsync();
        using var first = _factory.Services.CreateScope();
        using var second = _factory.Services.CreateScope();
        var dbA = first.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var dbB = second.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var a = await dbA.OutputCommitments.SingleAsync(x => x.Id == id);
        var b = await dbB.OutputCommitments.SingleAsync(x => x.Id == id);
        var original = a.RowVersion.ToArray();
        Assert.That(a.Revise(21m, _today, _now, _today.AddDays(1)).IsSuccess, Is.True);
        Assert.That((await first.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync()).IsSuccess, Is.True);
        Assert.That(b.Revise(22m, _today, _now, _today.AddDays(1)).IsSuccess, Is.True);
        var stale = await second.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync();
        Assert.That(stale.Error.Code, Is.EqualTo("Common.ConcurrencyConflict"));
        using var read = _factory.Services.CreateScope();
        var persisted = await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutputCommitments.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.Multiple(() =>
        {
            Assert.That(persisted.CommittedQuantity, Is.EqualTo(21m));
            Assert.That(persisted.RowVersion, Is.Not.EqualTo(original));
        });
    }

    [Test]
    public async Task Commitment_HardDelete_IsRejected()
    {
        var id = await SeedCommitmentAsync();
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var commitment = await db.OutputCommitments.SingleAsync(x => x.Id == id);
            db.OutputCommitments.Remove(commitment);
            Assert.ThrowsAsync<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync());
        }
        using var read = _factory.Services.CreateScope();
        var persisted = await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutputCommitments.AsNoTracking().SingleAsync(x => x.Id == id);
        Assert.That(persisted.CommittedQuantity, Is.EqualTo(20m));
    }

    [Test]
    public void Migration_Operations_AreLimitedToApprovedDeltaAndRefuseDowngrade()
    {
        var migration = new AddFe02ConcurrencyAndCommitmentWithdrawal();
        var operations = migration.UpOperations;
        var columns = operations.OfType<AddColumnOperation>().ToList();
        var removedIndex = operations.OfType<DropIndexOperation>().Single();
        var createdIndex = operations.OfType<CreateIndexOperation>().Single();
        Assert.Multiple(() =>
        {
            Assert.That(operations, Has.Count.EqualTo(8));
            Assert.That(columns, Has.Count.EqualTo(6));
            Assert.That(columns.Count(x => x.Name == "RowVersion" && x.IsRowVersion && x.ColumnType == "rowversion" && !x.IsNullable), Is.EqualTo(5));
            Assert.That(columns.Single(x => x.Name == "DeletedAt").IsNullable, Is.True);
            Assert.That(removedIndex.Name, Is.EqualTo("UX_OutputCommitments_MemberOrchardId_SupplyRequestItemId"));
            Assert.That(removedIndex.Table, Is.EqualTo("OutputCommitments"));
            Assert.That(createdIndex.Name, Is.EqualTo("UX_OutputCommitments_ActivePair"));
            Assert.That(createdIndex.IsUnique, Is.True);
            Assert.That(createdIndex.Filter, Is.EqualTo("[DeletedAt] IS NULL"));
            Assert.That(operations.OfType<DropColumnOperation>(), Is.Empty);
            Assert.That(operations.OfType<AlterColumnOperation>(), Is.Empty);
            Assert.That(operations.OfType<DropTableOperation>(), Is.Empty);
            Assert.That(operations.OfType<SqlOperation>(), Is.Empty);
        });
        Assert.Throws<NotSupportedException>(() => migration.DownOperations.ToList());
    }

    private async Task<Guid> SeedCommitmentAsync()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var suffix = Guid.NewGuid().ToString("N");
        var fruit = FruitType.Create($"Test fruit {suffix}");
        var unit = Unit.Create($"U-{suffix}", $"Test unit {suffix}");
        var orchard = MemberOrchard.Create($"Schema Test Orchard {suffix}", "Test Address");
        var contractResult = OutputContract.Create($"C-{suffix}", "Test Buyer", _today, _today.AddMonths(1));
        Assert.That(contractResult.IsSuccess, Is.True);
        var contract = contractResult.Value;
        var itemResult = contract.AddItem(fruit.Id, unit.Id, "Grade A", 100m, 10m, _today.AddDays(5));
        Assert.That(itemResult.IsSuccess, Is.True);
        var requestResult = OrchardSupplyRequest.Create(contract.Id, $"R-{suffix}");
        Assert.That(requestResult.IsSuccess, Is.True);
        var request = requestResult.Value;
        var supplyItem = request.AddItem(itemResult.Value.Id, 100m, "Grade A", _today.AddDays(1), _today.AddDays(5));
        Assert.That(supplyItem.IsSuccess, Is.True);
        var commitment = NewCommitment(orchard.Id, supplyItem.Value.Id, 20m);
        await db.AddRangeAsync(fruit, unit, orchard, contract, request, commitment);
#if !NAME_KEY_DROP
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = $"O-{suffix}".ToUpperInvariant();
        db.Entry(fruit).Property<string>("Code").CurrentValue = LegacyCatalogCode.Normalize($"F-{suffix}");
#endif
        await db.SaveChangesAsync();
        return commitment.Id;
    }

    private static OutputCommitment NewCommitment(Guid orchardId, Guid itemId, decimal quantity)
    {
        var result = OutputCommitment.Create(orchardId, itemId, quantity, _today, _now, _today.AddDays(1));
        Assert.That(result.IsSuccess, Is.True);
        return result.Value;
    }
}
