using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.InputProducts.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public sealed class ProductUnitCatalogIntegrationTests
{
    [Test]
    public async Task IsConflict_ActiveTransaction_ExcludesCommandTimeoutAndCancellation()
    {
        using var factory = new CustomWebApplicationFactory();
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();
        var transaction = services.GetRequiredService<IProductUnitTransaction>();
        var ct = CancellationToken.None;
        await services.GetRequiredService<IProductUnitResolver>().LoadAsync([Guid.NewGuid()], ct);
        try
        {
            Assert.That(db.Database.CurrentTransaction, Is.Not.Null);
            db.Database.SetCommandTimeout(1);
            var timeout = Assert.ThrowsAsync<SqlException>(async () =>
                await db.Database.ExecuteSqlRawAsync("WAITFOR DELAY '00:00:05';", ct))!;
            Assert.That(timeout.Number, Is.EqualTo(-2));
            Assert.Multiple(() =>
            {
                Assert.That(transaction.IsConflict(timeout), Is.False);
                Assert.That(transaction.IsConflict(new DbUpdateException("Save timed out.", timeout)), Is.False);
                Assert.That(transaction.IsConflict(new OperationCanceledException()), Is.False);
            });
        }
        finally
        {
            await transaction.AbortAsync(ct);
        }
    }

    [Test]
    public async Task LoadAsync_EmptyCatalog_HoldsFirstConfigurationUntilInventoryCommit()
    {
        using var factory = new CustomWebApplicationFactory();
        using var reader = factory.Services.CreateScope();
        using var writer = factory.Services.CreateScope();
        var db = reader.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var product = InputProduct.Create(Guid.NewGuid().ToString(), "Material", "Bag");
        var unit = Unit.Create(Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
        var orchard = MemberOrchard.Create(Guid.NewGuid().ToString(), "Address", 1000m);
        await db.AddRangeAsync(product, unit, orchard);
        db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", Guid.NewGuid().ToString("N")[..10].ToUpperInvariant());
        var ct = CancellationToken.None;
        await db.SaveChangesAsync(ct);
        var links = await reader.ServiceProvider.GetRequiredService<IProductUnitResolver>().LoadAsync([product.Id], ct);
        Assert.That(links[product.Id], Is.Empty);
        var item = InventoryItem.CreateConsumableMaterial(orchard.Id, "Material", unit.Id, 25m, product.Id);
        Assert.That(item.IsSuccess, Is.True);
        await db.InventoryItems.AddAsync(item.Value, ct);
        var other = writer.ServiceProvider;
        await other.GetRequiredService<IInputProductRepository>().GetForUpdateAsync(product.Id, product.RowVersion, ct);
        var attempt = other.GetRequiredService<IProductUnitCatalog>().SetForProductAsync(product.Id,
            [new(unit.Id, true, false, 1m, false)], ct);
        var waiting = !attempt.IsCompleted;
        var saved = await reader.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(ct);
        var rejected = await attempt;
        Assert.Multiple(() =>
        {
            Assert.That(waiting, Is.True);
            Assert.That(saved.IsSuccess, Is.True);
            Assert.That(rejected.Error, Is.EqualTo(ProductUnitErrors.InUse));
        });
    }

    [Test]
    public async Task SetForUnit_ExistingInventory_RejectsRemovalAndFactorChangeAtZeroBalance()
    {
        using var factory = new CustomWebApplicationFactory();
        using var seed = factory.Services.CreateScope();
        var db = seed.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var product = InputProduct.Create(Guid.NewGuid().ToString(), "Material", "Bag");
        var stock = Unit.Create(Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
        var bag = Unit.Create(Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
        var orchard = MemberOrchard.Create(Guid.NewGuid().ToString(), "Address", 1000m);
        var item = InventoryItem.CreateConsumableMaterial(orchard.Id, "Material", stock.Id, 25m, product.Id, bag.Id);
        var baseLink = InputProductUnit.Create(product.Id, stock.Id, true, false, 1m, false);
        var purchase = InputProductUnit.Create(product.Id, bag.Id, false, true, 25m, true);
        Assert.That(item.IsSuccess && baseLink.IsSuccess && purchase.IsSuccess, Is.True);
        await db.AddRangeAsync(product, stock, bag, orchard, item.Value, baseLink.Value, purchase.Value);
        db.Entry(orchard).SetLegacyCatalogCode("OrchardCode", Guid.NewGuid().ToString("N")[..10].ToUpperInvariant());
        var ct = CancellationToken.None;
        await db.SaveChangesAsync(ct);
        using var scope = factory.Services.CreateScope();
        var services = scope.ServiceProvider;
        await services.GetRequiredService<IUnitRepository>().GetForUpdateAsync(bag.Id, bag.RowVersion, ct);
        await services.GetRequiredService<IInputProductRepository>().GetForUpdateAsync(product.Id, product.RowVersion, ct);
        var catalog = services.GetRequiredService<IProductUnitCatalog>();
        var deactivate = await catalog.CheckUnitDeactivationAsync(bag.Id, ct);
        var remove = await catalog.SetForUnitAsync(bag.Id, [], ct);
        var change = await catalog.SetForUnitAsync(bag.Id, [new(product.Id, false, true, 50m, true)], ct);
        var clear = await catalog.SetForProductAsync(product.Id, [], ct);
        Assert.Multiple(() =>
        {
            Assert.That(deactivate.Error, Is.EqualTo(ProductUnitErrors.InUse));
            Assert.That(remove.Error, Is.EqualTo(ProductUnitErrors.InUse));
            Assert.That(change.Error, Is.EqualTo(ProductUnitErrors.InUse));
            Assert.That(clear.Error, Is.EqualTo(ProductUnitErrors.InUse));
        });
    }

    [Test]
    public async Task SetForUnit_TwoUnitsClaimSameStock_OnlyFirstCommits()
    {
        using var factory = new CustomWebApplicationFactory();
        using var seed = factory.Services.CreateScope();
        var db = seed.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var actor = await db.Users.AsNoTracking().Select(x => x.Id).FirstAsync();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddScoped<ICurrentUser>(provider => new TestUser(actor))));
        var product = InputProduct.Create(Guid.NewGuid().ToString(), "Material", "Bag");
        var first = Unit.Create(Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
        var second = Unit.Create(Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
        await db.AddRangeAsync(product, first, second);
        var ct = CancellationToken.None;
        await db.SaveChangesAsync(ct);
        using var owner = host.Services.CreateScope();
        using var contender = host.Services.CreateScope();
        var accepted = await ClaimAsync(owner.ServiceProvider, first);
        Assert.That(accepted.IsSuccess, Is.True);
        var competing = ClaimAsync(contender.ServiceProvider, second);
        var saved = await owner.ServiceProvider.GetRequiredService<IUnitOfWork>().SaveChangesAsync(ct);
        var rejected = await competing;
        var stock = await db.Set<InputProductUnit>().AsNoTracking()
            .SingleAsync(x => x.InputProductId == product.Id && x.IsStockUnit, ct);
        Assert.Multiple(() =>
        {
            Assert.That(saved.IsSuccess, Is.True);
            Assert.That(rejected.Error, Is.EqualTo(ProductUnitErrors.InvalidConfiguration));
            Assert.That(stock.UnitId, Is.EqualTo(first.Id));
        });

        async Task<HQSCare.Domain.Common.Result> ClaimAsync(IServiceProvider services, Unit unit)
        {
            await services.GetRequiredService<IUnitRepository>().GetForUpdateAsync(unit.Id, unit.RowVersion, ct);
            return await services.GetRequiredService<IProductUnitCatalog>().SetForUnitAsync(unit.Id,
                [new(product.Id, true, false, 1m, false)], ct);
        }
    }

    [Test]
    public async Task SetForProduct_SwapRoles_UpdatesBothTokensAndRejectsStaleReverseWrite()
    {
        using var factory = new CustomWebApplicationFactory();
        using var seed = factory.Services.CreateScope();
        var db = seed.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var actor = await db.Users.AsNoTracking().Select(x => x.Id).FirstAsync();
        using var host = factory.WithWebHostBuilder(builder => builder.ConfigureServices(services =>
            services.AddScoped<ICurrentUser>(provider => new TestUser(actor))));
        var product = InputProduct.Create(Guid.NewGuid().ToString(), "Material", "Bag");
        var first = Unit.Create(Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
        var second = Unit.Create(Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
        await db.AddRangeAsync(product, first, second);
        await db.SaveChangesAsync();
        var ct = CancellationToken.None;
        using var stale = host.Services.CreateScope();
        var staleUnit = await stale.ServiceProvider.GetRequiredService<IUnitRepository>()
            .GetForUpdateAsync(first.Id, first.RowVersion, ct);
        Assert.That(staleUnit, Is.Not.Null);

        await ReplaceAsync(first.Id, second.Id);
        await ReplaceAsync(second.Id, first.Id);
        using (var failed = host.Services.CreateScope())
        {
            var services = failed.ServiceProvider;
            var context = services.GetRequiredService<ApplicationDbContext>();
            var root = await context.Units.SingleAsync(x => x.Id == first.Id, ct);
            var removed = await services.GetRequiredService<IProductUnitCatalog>().SetForUnitAsync(first.Id, [], ct);
            Assert.That(removed.IsSuccess, Is.True);
            // Force SQL concurrency failure after the old edge has been removed inside the transaction.
            context.Entry(root).Property(x => x.RowVersion).OriginalValue = first.RowVersion;
            var rolledBack = await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(ct);
            Assert.That(rolledBack.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
            Assert.That(context.Database.CurrentTransaction, Is.Null);
        }

        using var verify = host.Services.CreateScope();
        var read = verify.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var links = await read.Set<InputProductUnit>().AsNoTracking().Where(x => x.InputProductId == product.Id).ToListAsync(ct);
        var histories = await read.Set<ChangeHistory>().AsNoTracking()
            .Where(x => x.EntityId == product.Id || x.EntityId == first.Id || x.EntityId == second.Id).ToListAsync(ct);
        var version = await read.Units.AsNoTracking().Where(x => x.Id == first.Id).Select(x => x.RowVersion).SingleAsync(ct);
        var staleResult = await stale.ServiceProvider.GetRequiredService<IProductUnitCatalog>()
            .SetForUnitAsync(first.Id, [], ct);
        Assert.Multiple(() =>
        {
            Assert.That(links.Single(x => x.IsStockUnit).UnitId, Is.EqualTo(second.Id));
            Assert.That(links.Single(x => x.IsDefaultPurchase).UnitId, Is.EqualTo(first.Id));
            Assert.That(version, Is.Not.EqualTo(first.RowVersion));
            Assert.That(histories, Has.Count.EqualTo(8));
            Assert.That(histories.All(x => x.ChangedBy == actor), Is.True);
            Assert.That(staleResult.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
        });

        async Task ReplaceAsync(Guid stock, Guid purchase)
        {
            using var scope = host.Services.CreateScope();
            var services = scope.ServiceProvider;
            var context = services.GetRequiredService<ApplicationDbContext>();
            var root = await context.InputProducts.SingleAsync(x => x.Id == product.Id, ct);
            var before = root.RowVersion;
            var result = await services.GetRequiredService<IProductUnitCatalog>().SetForProductAsync(product.Id,
                [new(stock, true, true, 1m, false), new(purchase, false, true, 25m, true)], ct);
            Assert.That(result.IsSuccess, Is.True);
            var saved = await services.GetRequiredService<IUnitOfWork>().SaveChangesAsync(ct);
            Assert.That(saved.IsSuccess, Is.True);
            Assert.That(root.RowVersion, Is.Not.EqualTo(before));
        }
    }

    private sealed class TestUser(Guid actor) : ICurrentUser
    {
        public Guid Id => actor;
        public Guid? IdOrNull => actor;
        public Guid SessionId { get; } = Guid.NewGuid();
        public bool IsInRole(string role) => false;
    }
}
