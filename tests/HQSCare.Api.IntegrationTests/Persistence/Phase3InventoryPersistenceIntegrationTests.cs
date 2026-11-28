using HQSCare.Api.IntegrationTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NetTopologySuite.Geometries;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Persistence;

[TestFixture]
public class Phase3InventoryPersistenceIntegrationTests
{
    private CustomWebApplicationFactory _factory = null!;
    private static readonly GeometryFactory _geometryFactory = new(new PrecisionModel(), 4326);
    private static readonly DateTimeOffset _now = new(2026, 10, 23, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly _today = new(2026, 10, 23);

    [SetUp]
    public void SetUp()
    {
        _factory = new CustomWebApplicationFactory();
    }

    [TearDown]
    public async Task TearDownAsync()
    {
        await _factory.DisposeAsync();
    }

    private static Polygon CreatePolygon(double x1, double y1, double x2, double y2)
    {
        return _geometryFactory.CreatePolygon([
            new Coordinate(x1, y1),
            new Coordinate(x2, y1),
            new Coordinate(x2, y2),
            new Coordinate(x1, y2),
            new Coordinate(x1, y1)
        ]);
    }

    [Test]
    public async Task RoundTrip_InventoryItem_And_Movements_ShouldPersistAndReloadCorrectly()
    {
        Guid orchardId;
        Guid unitId;
        Guid materialId;
        Guid toolId;
        Guid expenseId;

        // 1. Arrange & Act: Persist entities in scope 1
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var orchardLegacyCode = $"VO-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
            var orchard = MemberOrchard.Create("Vườn Kho Test", "Đồng Tháp", 5000m);
            await db.MemberOrchards.AddAsync(orchard);
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;
            orchardId = orchard.Id;

            var unit = Unit.Create($"U-{Guid.NewGuid():N}"[..8], "Kilogram", "kg");
            await db.Units.AddAsync(unit);
            unitId = unit.Id;

            await db.SaveChangesAsync();

            // Consumable material
            var material = InventoryItem.CreateConsumableMaterial(
                orchardId,
                "Phân bón NPK 20-20-15",
                unitId,
                conversionFactor: 50m,
                inputProductId: null,
                purchasePackage: "Bao 50kg").Value;

            material.RecordStockReceipt(10m, 500000m, _now);
            material.AdjustStock(520m, "Kiểm kê tăng thực tế", _now.AddDays(1));
            material.ConsumeMaterial(20m, _now.AddDays(2));
            await db.InventoryItems.AddAsync(material);
            materialId = material.Id;

            // Reusable tool
            var tool = InventoryItem.CreateReusableTool(
                orchardId,
                "Kéo cắt cành Nhật",
                unitId).Value;

            tool.RecordToolPurchase(10, 150000m, _now);
            tool.UpdateToolStatus(ToolStatus.Available, ToolStatus.Reserved, 3, _now.AddDays(1));
            await db.InventoryItems.AddAsync(tool);
            toolId = tool.Id;

            // Operational expense
            var expense = OperationalExpense.Create(
                orchardId,
                _today,
                1250000.75m,
                ExpenseCategory.Transport,
                "Chi phí vận chuyển phân bón nội bộ").Value;

            await db.OperationalExpenses.AddAsync(expense);
            expenseId = expense.Id;

            await db.SaveChangesAsync();
        }

        // 2. Assert: Reload in a fresh scope to verify physical DB persistence (not tracked cache)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var reloadedMaterial = await db.InventoryItems
                .Include(x => x.Movements)
                .FirstOrDefaultAsync(x => x.Id == materialId);

            Assert.That(reloadedMaterial, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(reloadedMaterial!.OnHandQuantity, Is.EqualTo(500m));
                Assert.That(reloadedMaterial.WeightedAverageCost, Is.EqualTo(10000m));
                Assert.That(reloadedMaterial.Movements, Has.Count.EqualTo(3));
                Assert.That(reloadedMaterial.Status, Is.EqualTo(InventoryItemStatus.Active));
                Assert.That(reloadedMaterial.ItemType, Is.EqualTo(InventoryItemType.ConsumableMaterial));
            });

            var reloadedTool = await db.InventoryItems
                .Include(x => x.Movements)
                .FirstOrDefaultAsync(x => x.Id == toolId);

            Assert.That(reloadedTool, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(reloadedTool!.AvailableQuantity, Is.EqualTo(7m));
                Assert.That(reloadedTool.ReservedQuantity, Is.EqualTo(3m));
                Assert.That(reloadedTool.Movements, Has.Count.EqualTo(2));
                Assert.That(reloadedTool.ItemType, Is.EqualTo(InventoryItemType.ReusableTool));
            });

            var reloadedExpense = await db.OperationalExpenses
                .FirstOrDefaultAsync(x => x.Id == expenseId);

            Assert.That(reloadedExpense, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(reloadedExpense!.MemberOrchardId, Is.EqualTo(orchardId));
                Assert.That(reloadedExpense.Amount, Is.EqualTo(1250000.75m));
                Assert.That(reloadedExpense.Category, Is.EqualTo(ExpenseCategory.Transport));
            });
        }
    }

    [Test]
    public async Task FilteredUniqueIndex_UQ_InventoryItem_Orchard_Product_EnforcesUniqueness()
    {
        Guid orchardId;
        Guid unitId;
        Guid productId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var orchardLegacyCode = $"VO-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
            var orchard = MemberOrchard.Create("Vườn UQ Index", "Tiền Giang", 4000m);
            await db.MemberOrchards.AddAsync(orchard);
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;
            orchardId = orchard.Id;

            var unit = Unit.Create($"U-{Guid.NewGuid():N}"[..8], "Gói", "goi");
            await db.Units.AddAsync(unit);
            unitId = unit.Id;

            var product = InputProduct.Create("Phân bón UQ Test", "Phân bón", "Gói 1kg");
            await db.InputProducts.AddAsync(product);
            productId = product.Id;

            await db.SaveChangesAsync();

            var item1 = InventoryItem.CreateConsumableMaterial(
                orchardId, "Item Có Sản Phẩm 1", unitId, 1m, productId).Value;
            await db.InventoryItems.AddAsync(item1);
            await db.SaveChangesAsync();

            // Trùng (MemberOrchardId, InputProductId) khi InputProductId != null -> Vi phạm UQ index
            var item2 = InventoryItem.CreateConsumableMaterial(
                orchardId, "Item Có Sản Phẩm 2", unitId, 1m, productId).Value;
            await db.InventoryItems.AddAsync(item2);

            Assert.ThrowsAsync<DbUpdateException>(async () => await db.SaveChangesAsync(),
                "Duplicate (MemberOrchardId, InputProductId) must be rejected by UQ_InventoryItem_Orchard_Product.");
        }

        // Multiple items with InputProductId = null in the same orchard must be allowed by filtered index
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var nullProductItem1 = InventoryItem.CreateConsumableMaterial(
                orchardId, "Vật tư tự do 1", unitId, 1m, inputProductId: null).Value;
            var nullProductItem2 = InventoryItem.CreateConsumableMaterial(
                orchardId, "Vật tư tự do 2", unitId, 1m, inputProductId: null).Value;

            await db.InventoryItems.AddRangeAsync(nullProductItem1, nullProductItem2);
            Assert.DoesNotThrowAsync(async () => await db.SaveChangesAsync(),
                "Filtered index must allow multiple items with InputProductId IS NULL for the same orchard.");
        }
    }

    [Test]
    public async Task NegativeOnHandQuantity_ShouldPersistSuccessfullyInDatabase()
    {
        Guid itemId;

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var orchardLegacyCode = $"VO-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
            var orchard = MemberOrchard.Create("Vườn Âm Kho", "Bến Tre", 2000m);
            await db.MemberOrchards.AddAsync(orchard);
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;

            var unit = Unit.Create($"U-{Guid.NewGuid():N}"[..8], "Lít", "l");
            await db.Units.AddAsync(unit);
            await db.SaveChangesAsync();

            var item = InventoryItem.CreateConsumableMaterial(
                orchard.Id,
                "Thuốc sinh học A",
                unit.Id,
                conversionFactor: 1m).Value;

            // Xuất kho khi chưa nhập tạo tồn kho âm tạm thời (GBR-91)
            item.ConsumeMaterial(15.5m, _now);
            await db.InventoryItems.AddAsync(item);
            itemId = item.Id;

            Assert.DoesNotThrowAsync(async () => await db.SaveChangesAsync(),
                "DB must not have a CHECK constraint on OnHandQuantity >= 0 (GBR-91 permits temporary negative stock).");
        }

        // Verify in fresh scope
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var reloaded = await db.InventoryItems.FirstOrDefaultAsync(x => x.Id == itemId);
            Assert.That(reloaded, Is.Not.Null);
            Assert.That(reloaded!.OnHandQuantity, Is.EqualTo(-15.5m));
        }
    }

    [Test]
    public async Task ToolStatusPools_EnforcesNonNegativeCheckConstraints()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

        var orchardLegacyCode = $"VO-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
        var orchard = MemberOrchard.Create("Vườn Check Pool", "Đồng Tháp", 3000m);
        await db.MemberOrchards.AddAsync(orchard);
        db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;

        var unit = Unit.Create($"U-{Guid.NewGuid():N}"[..8], "Cái", "cai");
        await db.Units.AddAsync(unit);
        await db.SaveChangesAsync();

        var tool = InventoryItem.CreateReusableTool(orchard.Id, "Kéo Cắt Cành", unit.Id).Value;
        await db.InventoryItems.AddAsync(tool);
        await db.SaveChangesAsync();

        // Ghi trực tiếp giá trị âm vào pool số lượng qua SQL để kích hoạt CHECK constraint trên DB
        Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(async () =>
        {
            await db.Database.ExecuteSqlRawAsync(
                "UPDATE [InventoryItems] SET [DamagedQuantity] = -1 WHERE [Id] = {0}", tool.Id);
        }, "CHECK constraint CK_InventoryItems_DamagedQuantity_NonNegative must reject negative quantity.");
    }

    [Test]
    public async Task OperationalExpense_PersistsWithZoneFK_And_NullDeferredFKs()
    {
        Guid orchardId;
        Guid zoneId;
        Guid expenseId;

        // 1. Arrange & Persist
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var orchardLegacyCode = $"VO-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
            var orchard = MemberOrchard.Create("Vườn Chi Phí Zone", "Vĩnh Long", 6000m);
            await db.MemberOrchards.AddAsync(orchard);
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;
            orchardId = orchard.Id;

            var zoneLegacyCode = "ZN-01";
            var zone = Zone.Create(orchard.Id, "Khu Vực A", CreatePolygon(106.1, 10.1, 106.3, 10.3));
            await db.Zones.AddAsync(zone);
            db.Entry(zone).Property<string>("ZoneCode").CurrentValue = zoneLegacyCode;
            zoneId = zone.Id;

            await db.SaveChangesAsync();

            var expense = OperationalExpense.Create(
                orchardId,
                _today,
                500000m,
                ExpenseCategory.EquipmentRental,
                note: "Thuê máy bơm tưới khu A",
                relatedZoneId: zoneId,
                relatedZone: zone).Value;

            await db.OperationalExpenses.AddAsync(expense);
            expenseId = expense.Id;
            await db.SaveChangesAsync();
        }

        // 2. Reload in fresh scope: Verify Zone FK and null deferred FKs
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var reloaded = await db.OperationalExpenses.FirstOrDefaultAsync(x => x.Id == expenseId);

            Assert.That(reloaded, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(reloaded!.RelatedZoneId, Is.EqualTo(zoneId));
                Assert.That(reloaded.RelatedCropSeasonId, Is.Null, "Deferred FK must be null in Batch 3.");
                Assert.That(reloaded.RelatedCareTaskId, Is.Null, "Deferred FK must be null in Batch 3.");
            });

            // 3. Delete Zone via raw parameterized SQL when dependent is untracked
            // Proves physical database ON DELETE SET NULL cascade (not EF Core in-memory relationship fixup).
            using (var deleteScope = _factory.Services.CreateScope())
            {
                var deleteDb = deleteScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                var rowsAffected = await deleteDb.Database.ExecuteSqlRawAsync(
                    "DELETE FROM [Zones] WHERE [Id] = {0}", zoneId);
                Assert.That(rowsAffected, Is.EqualTo(1), "Zone must be deleted successfully by SQL Server engine.");
            }
        }

        // 4. Reload in another fresh scope: verify RelatedZoneId has been set to null by SQL Server engine
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var reloaded = await db.OperationalExpenses.FirstOrDefaultAsync(x => x.Id == expenseId);

            Assert.That(reloaded, Is.Not.Null);
            Assert.That(reloaded!.RelatedZoneId, Is.Null, "Physical database ON DELETE SET NULL constraint must set RelatedZoneId to null.");
        }
    }

    [Test]
    public async Task RestrictDelete_MemberOrchard_And_Unit_WithInventory_ShouldFail()
    {
        Guid orchardId;
        Guid unitId;
        Guid itemId;

        // 1. Arrange: Persist MemberOrchard, Unit, and InventoryItem referencing them
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            var orchardLegacyCode = $"VO-{Guid.NewGuid():N}"[..10].Trim().ToUpperInvariant();
            var orchard = MemberOrchard.Create("Vườn Restrict Delete", "An Giang", 3500m);
            await db.MemberOrchards.AddAsync(orchard);
            db.Entry(orchard).Property<string>("OrchardCode").CurrentValue = orchardLegacyCode;
            orchardId = orchard.Id;

            var unit = Unit.Create($"U-{Guid.NewGuid():N}"[..8], "Chai", "chai");
            await db.Units.AddAsync(unit);
            unitId = unit.Id;

            await db.SaveChangesAsync();

            var item = InventoryItem.CreateConsumableMaterial(orchardId, "Vật tư test restrict", unitId).Value;
            await db.InventoryItems.AddAsync(item);
            itemId = item.Id;
            await db.SaveChangesAsync();
        }

        // 2. Act & Assert: Execute raw parameterized DELETE when dependent is untracked
        // Proves physical database RESTRICT FK enforcement at the SQL Server engine level (error 547)
        using (var deleteScope = _factory.Services.CreateScope())
        {
            var db = deleteScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();

            // Delete MemberOrchard when InventoryItems reference it -> Must fail with SqlException 547
            var exOrchard = Assert.ThrowsAsync<SqlException>(async () =>
            {
                await db.Database.ExecuteSqlRawAsync(
                    "DELETE FROM [MemberOrchards] WHERE [Id] = {0}", orchardId);
            });
            Assert.That(exOrchard, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(exOrchard!.Number, Is.EqualTo(547), "SQL Server error 547 must be raised for foreign key constraint violation.");
                Assert.That(exOrchard.Message, Does.Contain("FK_InventoryItems_MemberOrchards_MemberOrchardId"),
                    "Error message must specify FK_InventoryItems_MemberOrchards_MemberOrchardId.");
            });

            // Delete Unit when InventoryItems reference it -> Must fail with SqlException 547
            var exUnit = Assert.ThrowsAsync<SqlException>(async () =>
            {
                await db.Database.ExecuteSqlRawAsync(
                    "DELETE FROM [Units] WHERE [Id] = {0}", unitId);
            });
            Assert.That(exUnit, Is.Not.Null);
            Assert.Multiple(() =>
            {
                Assert.That(exUnit!.Number, Is.EqualTo(547), "SQL Server error 547 must be raised for foreign key constraint violation.");
                Assert.That(exUnit.Message, Does.Contain("FK_InventoryItems_Units_StockUnitId"),
                    "Error message must specify FK_InventoryItems_Units_StockUnitId.");
            });
        }

        // 3. Assert Preservation: Verify all records survive intact in fresh scope
        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var survivingOrchard = await db.MemberOrchards.AsNoTracking().FirstOrDefaultAsync(o => o.Id == orchardId);
            var survivingUnit = await db.Units.AsNoTracking().FirstOrDefaultAsync(u => u.Id == unitId);
            var survivingItem = await db.InventoryItems.AsNoTracking().FirstOrDefaultAsync(i => i.Id == itemId);

            Assert.Multiple(() =>
            {
                Assert.That(survivingOrchard, Is.Not.Null, "MemberOrchard must survive rejected delete.");
                Assert.That(survivingUnit, Is.Not.Null, "Unit must survive rejected delete.");
                Assert.That(survivingItem, Is.Not.Null, "InventoryItem must survive rejected delete.");
            });
        }
    }
}
