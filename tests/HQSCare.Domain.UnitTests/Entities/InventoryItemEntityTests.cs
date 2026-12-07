using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class InventoryItemEntityTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 23, 10, 0, 0, TimeSpan.Zero);

    [Test]
    public void CreateConsumableMaterial_WithValidParameters_ShouldInitializeCorrectly()
    {
        var orchardId = Guid.NewGuid();
        var unitId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var packageUnitId = Guid.NewGuid();

        var itemResult = InventoryItem.CreateConsumableMaterial(
            orchardId,
            "  NPK 20-20-15  ",
            unitId,
            conversionFactor: 50.0m,
            inputProductId: productId,
            purchasePackageUnitId: packageUnitId);

        Assert.That(itemResult.IsSuccess, Is.True);
        var item = itemResult.Value;

        Assert.Multiple(() =>
        {
            Assert.That(item.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(item.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(item.ItemType, Is.EqualTo(InventoryItemType.ConsumableMaterial));
            Assert.That(item.ItemName, Is.EqualTo("NPK 20-20-15"));
            Assert.That(item.StockUnitId, Is.EqualTo(unitId));
            Assert.That(item.InputProductId, Is.EqualTo(productId));
            Assert.That(item.PurchasePackageUnitId, Is.EqualTo(packageUnitId));
            Assert.That(item.PurchasePackage, Is.Null);
            Assert.That(item.ConversionFactor, Is.EqualTo(50.0m));
            Assert.That(item.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(item.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(item.MaterialAvailableQuantity, Is.EqualTo(0m));
            Assert.That(item.Status, Is.EqualTo(InventoryItemStatus.Active));
            Assert.That(item.WeightedAverageCost, Is.Null);
            Assert.That(item.Movements, Is.Empty);
        });
    }

    [Test]
    public void CreateConsumableMaterial_WithInvalidConversionFactor_ShouldReturnFailure()
    {
        var orchardId = Guid.NewGuid();
        var unitId = Guid.NewGuid();

        var zeroResult = InventoryItem.CreateConsumableMaterial(
            orchardId, "NPK 20-20-15", unitId, conversionFactor: 0m);

        Assert.That(zeroResult.IsFailure, Is.True);
        Assert.That(zeroResult.Error, Is.EqualTo(InventoryItemErrors.InvalidConversionFactor));

        var negativeResult = InventoryItem.CreateConsumableMaterial(
            orchardId, "NPK 20-20-15", unitId, conversionFactor: -5m);

        Assert.That(negativeResult.IsFailure, Is.True);
        Assert.That(negativeResult.Error, Is.EqualTo(InventoryItemErrors.InvalidConversionFactor));
    }

    [Test]
    public void CreateConsumableMaterial_WithEmptyName_ShouldReturnFailure()
    {
        var orchardId = Guid.NewGuid();
        var unitId = Guid.NewGuid();

        var result = InventoryItem.CreateConsumableMaterial(
            orchardId, "   ", unitId);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ItemNameRequired));
    }

    [Test]
    public void CreateReusableTool_WithValidParameters_ShouldInitializeCorrectly()
    {
        var orchardId = Guid.NewGuid();
        var unitId = Guid.NewGuid();

        var itemResult = InventoryItem.CreateReusableTool(
            orchardId,
            "  Keo cat canh  ",
            unitId);

        Assert.That(itemResult.IsSuccess, Is.True);
        var item = itemResult.Value;

        Assert.Multiple(() =>
        {
            Assert.That(item.ItemType, Is.EqualTo(InventoryItemType.ReusableTool));
            Assert.That(item.ItemName, Is.EqualTo("Keo cat canh"));
            Assert.That(item.ConversionFactor, Is.EqualTo(1.0m));
            Assert.That(item.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(item.AvailableQuantity, Is.EqualTo(0m));
            Assert.That(item.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(item.DamagedQuantity, Is.EqualTo(0m));
            Assert.That(item.LostQuantity, Is.EqualTo(0m));
            Assert.That(item.RetiredQuantity, Is.EqualTo(0m));
            Assert.That(item.WeightedAverageCost, Is.Null);
            Assert.That(item.Movements, Is.Empty);
        });

        // Record tool purchase
        var purchaseResult = item.RecordToolPurchase(10, 150000m, _now);
        Assert.That(purchaseResult.IsSuccess, Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(item.AvailableQuantity, Is.EqualTo(10m));
            Assert.That(item.Movements, Has.Count.EqualTo(1));
        });

        var movement = item.Movements.First();
        Assert.Multiple(() =>
        {
            Assert.That(movement.MovementType, Is.EqualTo(MovementType.ToolPurchase));
            Assert.That(movement.Quantity, Is.EqualTo(10m));
            Assert.That(movement.UnitPrice, Is.EqualTo(150000m));
            Assert.That(movement.Amount, Is.EqualTo(1500000m));
        });
    }

    [Test]
    public void RecordStockReceipt_WhenPreviousOnHandZeroOrNegative_ShouldSetWacToUnitPriceInStockUnit()
    {
        var item = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Phan Huu Co", Guid.NewGuid(), conversionFactor: 50m).Value;

        // 10 bao @ 500,000 VND / bao => 500 kg, unitPriceInStockUnit = 10,000 VND / kg
        var result = item.RecordStockReceipt(
            packageQuantity: 10m,
            packagePrice: 500000m,
            movementDate: _now);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.OnHandQuantity, Is.EqualTo(500m));
            Assert.That(item.WeightedAverageCost, Is.EqualTo(10000m));
            Assert.That(item.Movements, Has.Count.EqualTo(1));
        });

        var mov = item.Movements.First();
        Assert.Multiple(() =>
        {
            Assert.That(mov.MovementType, Is.EqualTo(MovementType.Receipt));
            Assert.That(mov.Quantity, Is.EqualTo(500m));
            Assert.That(mov.PackageQuantity, Is.EqualTo(10m));
            Assert.That(mov.UnitPrice, Is.EqualTo(10000m));
            Assert.That(mov.Amount, Is.EqualTo(5000000m));
        });
    }

    [Test]
    public void RecordStockReceipt_WhenPreviousOnHandNegative_ShouldSetWacDirectlyPerGBR118()
    {
        var item = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Dam Hat Vang", Guid.NewGuid(), conversionFactor: 1m).Value;

        // Xuat kho truoc khi nhap hoa don tao ton kho am (GBR-91)
        item.ConsumeMaterial(30m, _now);
        Assert.Multiple(() =>
        {
            Assert.That(item.OnHandQuantity, Is.EqualTo(-30m));
            Assert.That(item.WeightedAverageCost, Is.Null);
        });

        // Nhap kho prospective khi OnHand < 0 (GBR-118): gan truc tiep WAC = unitPrice, khong hoi to
        var receiptResult = item.RecordStockReceipt(
            packageQuantity: 10m,
            packagePrice: 100000m,
            movementDate: _now.AddDays(1));

        Assert.That(receiptResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.OnHandQuantity, Is.EqualTo(-20m));
            Assert.That(item.WeightedAverageCost, Is.EqualTo(100000m));
            Assert.That(item.Movements, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public void RecordStockReceipt_WhenPreviousOnHandPositiveAndWacNull_ShouldEstablishBaselineWac()
    {
        var item = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Thuoc BVTV", Guid.NewGuid(), conversionFactor: 1m).Value;

        // Tao ton kho duong nhung WAC null thuc su qua AdjustStock (GBR-94, GBR-96)
        var adjustResult = item.AdjustStock(10m, "Kiem ke ton kho ban dau chua co chung tu gia", _now);
        Assert.That(adjustResult.IsSuccess, Is.True);

        // Assert preconditions: OnHand > 0 va WAC == null
        Assert.Multiple(() =>
        {
            Assert.That(item.OnHandQuantity, Is.EqualTo(10m));
            Assert.That(item.WeightedAverageCost, Is.Null);
        });

        // Record receipt voi gia 120,000 VND/chai: thiet lap baseline WAC cho toan bo so luong
        var result = item.RecordStockReceipt(
            packageQuantity: 5m,
            packagePrice: 120000m,
            movementDate: _now.AddDays(1));

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.OnHandQuantity, Is.EqualTo(15m));
            Assert.That(item.WeightedAverageCost, Is.EqualTo(120000m));
            Assert.That(item.Movements, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public void RecordStockReceipt_WhenPreviousOnHandPositiveAndWacNotNull_ShouldCalculateWacCorrectly()
    {
        var item = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Phan NPK", Guid.NewGuid(), conversionFactor: 1m).Value;

        // Lần 1: 100 kg @ 10,000 VND/kg
        item.RecordStockReceipt(100m, 10000m, _now);
        Assert.That(item.WeightedAverageCost, Is.EqualTo(10000m));
        Assert.That(item.OnHandQuantity, Is.EqualTo(100m));

        // Lần 2: 50 kg @ 13,000 VND/kg
        // New WAC = ((100 * 10000) + (50 * 13000)) / (100 + 50)
        //         = (1,000,000 + 650,000) / 150 = 1,650,000 / 150 = 11,000 VND/kg
        var result = item.RecordStockReceipt(50m, 13000m, _now.AddDays(1));

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.OnHandQuantity, Is.EqualTo(150m));
            Assert.That(item.WeightedAverageCost, Is.EqualTo(11000m));
            Assert.That(item.Movements, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public void RecordStockReceipt_WithDecimals_ShouldRoundWacTo4DecimalsBankersRounding()
    {
        // Kiem chung chinh xac Banker's Rounding (MidpointRounding.ToEven) tai diem midpoint
        // Case A: Chu so thu 4 la chan (2), tiep theo la 5 (midpoint) => lam tron xuong chu so chan 2
        var itemEven = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Phan Vi Sinh A", Guid.NewGuid(), conversionFactor: 1m).Value;

        itemEven.RecordStockReceipt(1m, 10m, _now); // 1 kg @ 10.0000
        // (1 * 10 + 1 * 10.0005) / 2 = 20.0005 / 2 = 10.00025 -> Even 2 giu nguyen 10.0002
        itemEven.RecordStockReceipt(1m, 10.0005m, _now.AddDays(1));

        // Case B: Chu so thu 4 la le (1), tiep theo la 5 (midpoint) => lam tron len chu so chan 2
        var itemOdd = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Phan Vi Sinh B", Guid.NewGuid(), conversionFactor: 1m).Value;

        itemOdd.RecordStockReceipt(1m, 10m, _now); // 1 kg @ 10.0000
        // (1 * 10 + 1 * 10.0003) / 2 = 20.0003 / 2 = 10.00015 -> Odd 1 lam tron len 10.0002
        itemOdd.RecordStockReceipt(1m, 10.0003m, _now.AddDays(1));

        Assert.Multiple(() =>
        {
            Assert.That(itemEven.WeightedAverageCost, Is.EqualTo(10.0002m), "10.00025 rounds to even 10.0002.");
            Assert.That(itemOdd.WeightedAverageCost, Is.EqualTo(10.0002m), "10.00015 rounds to even 10.0002.");
        });
    }

    [Test]
    public void RecordStockReceipt_WithNonPositiveQuantityOrPrice_ShouldFail()
    {
        var item = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Phan Test", Guid.NewGuid(), conversionFactor: 1m).Value;

        var zeroQty = item.RecordStockReceipt(0m, 10000m, _now);
        Assert.That(zeroQty.IsFailure, Is.True);
        Assert.That(zeroQty.Error, Is.EqualTo(InventoryItemErrors.InvalidReceiptPrice));

        var negativeQty = item.RecordStockReceipt(-5m, 10000m, _now);
        Assert.That(negativeQty.IsFailure, Is.True);
        Assert.That(negativeQty.Error, Is.EqualTo(InventoryItemErrors.InvalidReceiptPrice));

        var zeroPrice = item.RecordStockReceipt(10m, 0m, _now);
        Assert.That(zeroPrice.IsFailure, Is.True);
        Assert.That(zeroPrice.Error, Is.EqualTo(InventoryItemErrors.InvalidReceiptPrice));

        var negativePrice = item.RecordStockReceipt(10m, -500m, _now);
        Assert.That(negativePrice.IsFailure, Is.True);
        Assert.That(negativePrice.Error, Is.EqualTo(InventoryItemErrors.InvalidReceiptPrice));
    }

    [Test]
    public void ConsumeMaterial_ShouldAllowTemporaryNegativeOnHand_PerGBR91()
    {
        var item = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Phan Dam", Guid.NewGuid(), conversionFactor: 1m).Value;

        // Initial on-hand = 0. Xuất dùng 50 kg trước khi làm thủ tục nhập kho (GBR-91)
        var result = item.ConsumeMaterial(50m, _now, note: "Xuat dung truoc khi nhap hoa don");

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.OnHandQuantity, Is.EqualTo(-50m));
            Assert.That(item.MaterialAvailableQuantity, Is.EqualTo(-50m));
            Assert.That(item.Movements, Has.Count.EqualTo(1));
        });

        var mov = item.Movements.First();
        Assert.Multiple(() =>
        {
            Assert.That(mov.MovementType, Is.EqualTo(MovementType.Consumption));
            Assert.That(mov.Quantity, Is.EqualTo(50m));
        });
    }

    [Test]
    public void AdjustStock_WithReason_ShouldUpdatePhysicalQuantity()
    {
        var item = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Phan Kali", Guid.NewGuid(), conversionFactor: 1m).Value;

        item.RecordStockReceipt(100m, 10000m, _now);
        Assert.That(item.OnHandQuantity, Is.EqualTo(100m));

        var adjustResult = item.AdjustStock(95m, "Kiem ke hao hut tu nhien", _now.AddDays(1));
        Assert.That(adjustResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.OnHandQuantity, Is.EqualTo(95m));
            Assert.That(item.Movements, Has.Count.EqualTo(2));
        });

        var mov = item.Movements.Last();
        Assert.Multiple(() =>
        {
            Assert.That(mov.MovementType, Is.EqualTo(MovementType.Adjustment));
            Assert.That(mov.Quantity, Is.EqualTo(-5m));
            Assert.That(mov.Reason, Is.EqualTo("Kiem ke hao hut tu nhien"));
        });
    }

    [Test]
    public void AdjustStock_WithoutReason_ShouldFail()
    {
        var item = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Phan Kali", Guid.NewGuid(), conversionFactor: 1m).Value;

        var result = item.AdjustStock(95m, "   ", _now);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.AdjustmentReasonRequired));
    }

    [Test]
    public void AdjustStock_WithNegativePhysicalCount_ShouldFail()
    {
        var item = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Phan Kali", Guid.NewGuid(), conversionFactor: 1m).Value;

        var result = item.AdjustStock(-1m, "Kiem ke sai", _now);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.NegativePhysicalCount));
    }

    [Test]
    public void AdjustStock_PositiveAdjustment_WhenWacExists_ShouldRecordWacInMovementWithoutModifyingWac()
    {
        // R5: UC-071:901 va GBR-96: Dieu chinh tang dinh gia theo average cost hien tai, khong phai purchase expense
        var item = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Phan Kali", Guid.NewGuid(), conversionFactor: 1m).Value;

        // Pre-state: receipt 100 kg @ 10,000 VND => WAC = 10,000 VND
        item.RecordStockReceipt(100m, 10000m, _now);
        Assert.That(item.WeightedAverageCost, Is.EqualTo(10000m));
        Assert.That(item.OnHandQuantity, Is.EqualTo(100m));

        // AdjustStock len 110 kg (delta +10 kg): phai ghi UnitPrice=10,000 va Amount=100,000 VND
        var adjustResult = item.AdjustStock(110m, "Kiem ke du ton kho thuc te", _now.AddDays(1));
        Assert.That(adjustResult.IsSuccess, Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(item.OnHandQuantity, Is.EqualTo(110m));
            Assert.That(item.WeightedAverageCost, Is.EqualTo(10000m), "WAC must remain unchanged (not modified by adjustment).");
            Assert.That(item.Movements, Has.Count.EqualTo(2));
        });

        var movement = item.Movements.Last();
        Assert.Multiple(() =>
        {
            Assert.That(movement.MovementType, Is.EqualTo(MovementType.Adjustment));
            Assert.That(movement.Quantity, Is.EqualTo(10m));
            Assert.That(movement.UnitPrice, Is.EqualTo(10000m), "Positive adjustment must record current WAC as UnitPrice.");
            Assert.That(movement.Amount, Is.EqualTo(100000m), "Positive adjustment must record delta * WAC as Amount.");
            Assert.That(movement.Reason, Is.EqualTo("Kiem ke du ton kho thuc te"));
        });
    }

    [Test]
    public void AdjustStock_PositiveAdjustment_WhenWacNull_ShouldLeavePriceAndAmountNull()
    {
        // R5: Khi WAC chua biet, giu unknown (null), khong gia dinh null = 0
        var item = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Vat Tu Moi", Guid.NewGuid(), conversionFactor: 1m).Value;

        var adjustResult = item.AdjustStock(10m, "Ton kho dau ky chua ro gia", _now);
        Assert.That(adjustResult.IsSuccess, Is.True);

        Assert.Multiple(() =>
        {
            Assert.That(item.OnHandQuantity, Is.EqualTo(10m));
            Assert.That(item.WeightedAverageCost, Is.Null, "WAC must remain null.");
            Assert.That(item.Movements, Has.Count.EqualTo(1));
        });

        var movement = item.Movements.First();
        Assert.Multiple(() =>
        {
            Assert.That(movement.MovementType, Is.EqualTo(MovementType.Adjustment));
            Assert.That(movement.Quantity, Is.EqualTo(10m));
            Assert.That(movement.UnitPrice, Is.Null, "UnitPrice must remain null when WAC is unknown.");
            Assert.That(movement.Amount, Is.Null, "Amount must remain null when WAC is unknown.");
        });
    }

    [Test]
    public void RecordToolPurchase_WithNonPositiveQuantity_ShouldFail()
    {
        var tool = InventoryItem.CreateReusableTool(
            Guid.NewGuid(), "Keo Cat Canh", Guid.NewGuid()).Value;

        var zeroQty = tool.RecordToolPurchase(0, 50000m, _now);
        Assert.That(zeroQty.IsFailure, Is.True);
        Assert.That(zeroQty.Error, Is.EqualTo(InventoryItemErrors.InvalidToolQuantity));

        var negativeQty = tool.RecordToolPurchase(-3, 50000m, _now);
        Assert.That(negativeQty.IsFailure, Is.True);
        Assert.That(negativeQty.Error, Is.EqualTo(InventoryItemErrors.InvalidToolQuantity));
    }

    [Test]
    public void RecordToolPurchase_WithNegativeOrNullPrice_ShouldFail()
    {
        // R3: unitPrice bat buoc, khong am (0 hop le per UC-070:889-890)
        var tool = InventoryItem.CreateReusableTool(
            Guid.NewGuid(), "May Cat Co", Guid.NewGuid()).Value;

        var nullPriceResult = tool.RecordToolPurchase(1, null, _now);
        Assert.That(nullPriceResult.IsFailure, Is.True);
        Assert.That(nullPriceResult.Error, Is.EqualTo(InventoryItemErrors.InvalidToolPrice));
        Assert.That(tool.AvailableQuantity, Is.EqualTo(0m));

        var negativePriceResult = tool.RecordToolPurchase(2, -100000m, _now);
        Assert.That(negativePriceResult.IsFailure, Is.True);
        Assert.That(negativePriceResult.Error, Is.EqualTo(InventoryItemErrors.InvalidToolPrice));
        Assert.That(tool.AvailableQuantity, Is.EqualTo(0m));
    }

    [Test]
    public void RecordToolPurchase_WithZeroPrice_ShouldSucceedWithZeroAmount()
    {
        // R3: Gia 0 VND la hop le (duoc tang/vien tro), Amount = 0m
        var tool = InventoryItem.CreateReusableTool(
            Guid.NewGuid(), "May Cat Co Cu", Guid.NewGuid()).Value;

        var result = tool.RecordToolPurchase(2, 0m, _now);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(tool.AvailableQuantity, Is.EqualTo(2m));
            Assert.That(tool.Movements, Has.Count.EqualTo(1));
            Assert.That(tool.Movements.First().Amount, Is.EqualTo(0m));
        });
    }

    [Test]
    public void Operations_OnWrongItemType_ShouldFailWithInvalidItemType()
    {
        // R1: Cham thao tac sai ItemType per GBR-82, UC-070:890, SPEC:71,87,92,97
        var material = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Phan Bon", Guid.NewGuid()).Value;

        var tool = InventoryItem.CreateReusableTool(
            Guid.NewGuid(), "Keo Cat", Guid.NewGuid()).Value;

        // Material khong duoc goi thao tac Tool
        var toolPurchaseOnMaterial = material.RecordToolPurchase(2, 100000m, _now);
        Assert.That(toolPurchaseOnMaterial.IsFailure, Is.True);
        Assert.That(toolPurchaseOnMaterial.Error, Is.EqualTo(InventoryItemErrors.InvalidItemType));
        Assert.That(material.AvailableQuantity, Is.EqualTo(0m));
        Assert.That(material.Movements, Is.Empty);

        var toolStatusOnMaterial = material.UpdateToolStatus(ToolStatus.Available, ToolStatus.Reserved, 1, _now);
        Assert.That(toolStatusOnMaterial.IsFailure, Is.True);
        Assert.That(toolStatusOnMaterial.Error, Is.EqualTo(InventoryItemErrors.InvalidItemType));

        // Tool khong duoc goi thao tac Material
        var receiptOnTool = tool.RecordStockReceipt(5m, 100000m, _now);
        Assert.That(receiptOnTool.IsFailure, Is.True);
        Assert.That(receiptOnTool.Error, Is.EqualTo(InventoryItemErrors.InvalidItemType));
        Assert.That(tool.OnHandQuantity, Is.EqualTo(0m));
        Assert.That(tool.WeightedAverageCost, Is.Null);

        var adjustOnTool = tool.AdjustStock(10m, "Kiem ke tool", _now);
        Assert.That(adjustOnTool.IsFailure, Is.True);
        Assert.That(adjustOnTool.Error, Is.EqualTo(InventoryItemErrors.InvalidItemType));

        var consumeOnTool = tool.ConsumeMaterial(2m, _now);
        Assert.That(consumeOnTool.IsFailure, Is.True);
        Assert.That(consumeOnTool.Error, Is.EqualTo(InventoryItemErrors.InvalidItemType));
    }

    [Test]
    public void UpdateToolStatus_WithInvalidTransitionOrEnum_ShouldFailAndPreservePoolQuantities()
    {
        // R2: Kiem tra enum va ma tran chuyen doi hop le per SPEC:261-268
        var tool = InventoryItem.CreateReusableTool(
            Guid.NewGuid(), "Binh Xit", Guid.NewGuid()).Value;

        tool.RecordToolPurchase(5, 500000m, _now);
        Assert.That(tool.AvailableQuantity, Is.EqualTo(5m));

        // 1. Enum dich khong hop le
        var invalidEnumResult = tool.UpdateToolStatus(ToolStatus.Available, (ToolStatus)999, 2, _now);
        Assert.That(invalidEnumResult.IsFailure, Is.True);
        Assert.That(invalidEnumResult.Error, Is.EqualTo(InventoryItemErrors.InvalidTransition));
        Assert.That(tool.AvailableQuantity, Is.EqualTo(5m), "Pool quantity must not be deducted on invalid transition.");

        // 2. Canh chuyen khong hop le: Lost -> Damaged (khong co trong ma tran SPEC §6.2, §14.3)
        var lostToDamaged = tool.UpdateToolStatus(ToolStatus.Lost, ToolStatus.Damaged, 1, _now);
        Assert.That(lostToDamaged.IsFailure, Is.True);
        Assert.That(lostToDamaged.Error, Is.EqualTo(InventoryItemErrors.InvalidTransition));

        // 3. Chuyen cung mot pool: Available -> Available hoac Reserved -> InUse
        var samePoolResult = tool.UpdateToolStatus(ToolStatus.Available, ToolStatus.Available, 1, _now);
        Assert.That(samePoolResult.IsFailure, Is.True);
        Assert.That(samePoolResult.Error, Is.EqualTo(InventoryItemErrors.InvalidTransition));

        var reservedToInUse = tool.UpdateToolStatus(ToolStatus.Reserved, ToolStatus.InUse, 1, _now);
        Assert.That(reservedToInUse.IsFailure, Is.True);
        Assert.That(reservedToInUse.Error, Is.EqualTo(InventoryItemErrors.InvalidTransition));

        // Verify tong so luong tool trong cac pool van bao toan dung 5
        Assert.Multiple(() =>
        {
            Assert.That(tool.AvailableQuantity, Is.EqualTo(5m));
            Assert.That(tool.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(tool.DamagedQuantity, Is.EqualTo(0m));
            Assert.That(tool.LostQuantity, Is.EqualTo(0m));
            Assert.That(tool.RetiredQuantity, Is.EqualTo(0m));
        });
    }

    [Test]
    public void UpdateToolStatus_ValidTransitions_ShouldUpdatePoolsCorrectly()
    {
        // R2: Kiem chung toan bo cac canh hop le theo ma tran SPEC:261-268
        var tool = InventoryItem.CreateReusableTool(
            Guid.NewGuid(), "Kiem Tra Toan Bo Pool", Guid.NewGuid()).Value;

        tool.RecordToolPurchase(10, 100000m, _now); // Available = 10

        // 1. Available -> Reserved (Xuat muon)
        Assert.That(tool.UpdateToolStatus(ToolStatus.Available, ToolStatus.Reserved, 4, _now).IsSuccess, Is.True);
        Assert.That(tool.AvailableQuantity, Is.EqualTo(6m));
        Assert.That(tool.ReservedQuantity, Is.EqualTo(4m));

        // 2. Reserved -> Available (Tra cong cu)
        Assert.That(tool.UpdateToolStatus(ToolStatus.Reserved, ToolStatus.Available, 1, _now).IsSuccess, Is.True);
        Assert.That(tool.AvailableQuantity, Is.EqualTo(7m));
        Assert.That(tool.ReservedQuantity, Is.EqualTo(3m));

        // 3. Available -> Damaged (Bao hong tu Available)
        Assert.That(tool.UpdateToolStatus(ToolStatus.Available, ToolStatus.Damaged, 2, _now).IsSuccess, Is.True);
        Assert.That(tool.AvailableQuantity, Is.EqualTo(5m));
        Assert.That(tool.DamagedQuantity, Is.EqualTo(2m));

        // 4. Reserved -> Damaged (Bao hong tu InUse)
        Assert.That(tool.UpdateToolStatus(ToolStatus.Reserved, ToolStatus.Damaged, 1, _now).IsSuccess, Is.True);
        Assert.That(tool.ReservedQuantity, Is.EqualTo(2m));
        Assert.That(tool.DamagedQuantity, Is.EqualTo(3m));

        // 5. Damaged -> Available (Sua chua xong)
        Assert.That(tool.UpdateToolStatus(ToolStatus.Damaged, ToolStatus.Available, 1, _now).IsSuccess, Is.True);
        Assert.That(tool.DamagedQuantity, Is.EqualTo(2m));
        Assert.That(tool.AvailableQuantity, Is.EqualTo(6m));

        // 6. Available -> Lost (Bao mat tu Available)
        Assert.That(tool.UpdateToolStatus(ToolStatus.Available, ToolStatus.Lost, 1, _now).IsSuccess, Is.True);
        Assert.That(tool.AvailableQuantity, Is.EqualTo(5m));
        Assert.That(tool.LostQuantity, Is.EqualTo(1m));

        // 7. Reserved -> Lost (Bao mat tu InUse)
        Assert.That(tool.UpdateToolStatus(ToolStatus.Reserved, ToolStatus.Lost, 1, _now).IsSuccess, Is.True);
        Assert.That(tool.ReservedQuantity, Is.EqualTo(1m));
        Assert.That(tool.LostQuantity, Is.EqualTo(2m));

        // 8. Damaged -> Retired (Thanh ly tu Damaged)
        Assert.That(tool.UpdateToolStatus(ToolStatus.Damaged, ToolStatus.Retired, 1, _now).IsSuccess, Is.True);
        Assert.That(tool.DamagedQuantity, Is.EqualTo(1m));
        Assert.That(tool.RetiredQuantity, Is.EqualTo(1m));

        // 9. Lost -> Retired (Thanh ly tu Lost)
        Assert.That(tool.UpdateToolStatus(ToolStatus.Lost, ToolStatus.Retired, 1, _now).IsSuccess, Is.True);
        Assert.That(tool.LostQuantity, Is.EqualTo(1m));
        Assert.That(tool.RetiredQuantity, Is.EqualTo(2m));

        // 10. Available -> Retired (Thanh ly truc tiep tu Available)
        Assert.That(tool.UpdateToolStatus(ToolStatus.Available, ToolStatus.Retired, 1, _now).IsSuccess, Is.True);
        Assert.That(tool.AvailableQuantity, Is.EqualTo(4m));
        Assert.That(tool.RetiredQuantity, Is.EqualTo(3m));

        // Tong so luong cong cu: 4 (Available) + 1 (Reserved) + 1 (Damaged) + 1 (Lost) + 3 (Retired) = 10
        decimal total = tool.AvailableQuantity + tool.ReservedQuantity + tool.DamagedQuantity + tool.LostQuantity + tool.RetiredQuantity;
        Assert.That(total, Is.EqualTo(10m), "Total tool count across all pools must be exactly preserved.");
    }

    [Test]
    public void UpdateToolStatus_LostToAvailable_ShouldMoveQuantityAndRecordMovement()
    {
        // 1. Tao tool va ghi nhan mua moi
        var tool = InventoryItem.CreateReusableTool(
            Guid.NewGuid(), "Keo Tim Lai", Guid.NewGuid()).Value;

        tool.RecordToolPurchase(5, 500000m, _now);

        // 2. Chuyen Available -> Lost
        var lostResult = tool.UpdateToolStatus(ToolStatus.Available, ToolStatus.Lost, 3, _now);
        Assert.That(lostResult.IsSuccess, Is.True);

        // 3. Chuyen Lost -> Available (tim lai duoc)
        var result = tool.UpdateToolStatus(ToolStatus.Lost, ToolStatus.Available, 2, _now.AddHours(1), "  Found in shed  ");

        // 4. Assert cac pool va movement
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(tool.AvailableQuantity, Is.EqualTo(4m));
            Assert.That(tool.LostQuantity, Is.EqualTo(1m));
            Assert.That(tool.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(tool.DamagedQuantity, Is.EqualTo(0m));
            Assert.That(tool.RetiredQuantity, Is.EqualTo(0m));

            Assert.That(tool.Movements, Has.Count.EqualTo(3));
            var movement = tool.Movements.Last();
            Assert.That(movement.MovementType, Is.EqualTo(MovementType.ToolStatusChange));
            Assert.That(movement.Quantity, Is.EqualTo(2m));
            Assert.That(movement.FromToolStatus, Is.EqualTo(ToolStatus.Lost));
            Assert.That(movement.ToToolStatus, Is.EqualTo(ToolStatus.Available));
            Assert.That(movement.SourceType, Is.EqualTo(MovementSourceType.StockCorrection));
            Assert.That(movement.Reason, Is.Null);
            Assert.That(movement.UnitPrice, Is.Null);
            Assert.That(movement.Amount, Is.Null);
            Assert.That(movement.MovementDate, Is.EqualTo(_now.AddHours(1)));
            Assert.That(movement.Note, Is.EqualTo("Found in shed"));
        });

        // 5. Chuyen vuot qua so luong pool Lost hien tai (con 1 ma doi chuyen 2)
        var insufficientResult = tool.UpdateToolStatus(ToolStatus.Lost, ToolStatus.Available, 2, _now);
        Assert.Multiple(() =>
        {
            Assert.That(insufficientResult.IsFailure, Is.True);
            Assert.That(insufficientResult.Error, Is.EqualTo(InventoryItemErrors.InsufficientSourcePool));
            Assert.That(tool.LostQuantity, Is.EqualTo(1m));
            Assert.That(tool.AvailableQuantity, Is.EqualTo(4m));
            Assert.That(tool.Movements, Has.Count.EqualTo(3));
        });
    }

    [Test]
    public void UpdateToolStatus_AvailableToReserved_ShouldUpdatePoolsCorrectly()
    {
        var tool = InventoryItem.CreateReusableTool(
            Guid.NewGuid(), "Binh phun thuoc", Guid.NewGuid()).Value;

        tool.RecordToolPurchase(5, 800000m, _now);

        var result = tool.UpdateToolStatus(
            ToolStatus.Available,
            ToolStatus.Reserved,
            quantity: 2,
            movementDate: _now,
            note: "Dat truoc cho vu thu hoach");

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(tool.AvailableQuantity, Is.EqualTo(3m));
            Assert.That(tool.ReservedQuantity, Is.EqualTo(2m));
            Assert.That(tool.Movements, Has.Count.EqualTo(2));
        });
    }

    [Test]
    public void UpdateToolStatus_WhenInsufficientQuantityInSourcePool_ShouldFail()
    {
        var tool = InventoryItem.CreateReusableTool(
            Guid.NewGuid(), "Binh phun thuoc", Guid.NewGuid()).Value;

        tool.RecordToolPurchase(2, 800000m, _now);

        var result = tool.UpdateToolStatus(
            ToolStatus.Available,
            ToolStatus.Damaged,
            quantity: 5,
            movementDate: _now);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InsufficientSourcePool));
    }

    [Test]
    public void Retire_ShouldTransitionStatusToRetiredAndPreserveMovementHistory()
    {
        var item = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Vat tu cu", Guid.NewGuid(), conversionFactor: 1m).Value;

        // Tao lich su bien dong truoc khi retire per W3/R7
        item.RecordStockReceipt(10m, 50000m, _now);
        item.AdjustStock(8m, "Kiem ke truoc khi dong ma", _now.AddDays(1));
        Assert.That(item.Movements, Has.Count.EqualTo(2));
        Assert.That(item.Status, Is.EqualTo(InventoryItemStatus.Active));

        var retireResult = item.Retire();
        Assert.That(retireResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.Status, Is.EqualTo(InventoryItemStatus.Retired));
            Assert.That(item.Movements, Has.Count.EqualTo(2), "Retire must preserve all past movement history.");
            Assert.That(item.OnHandQuantity, Is.EqualTo(8m), "OnHandQuantity must be preserved.");
        });

        var secondRetireResult = item.Retire();
        Assert.That(secondRetireResult.IsFailure, Is.True);
        Assert.That(secondRetireResult.Error, Is.EqualTo(InventoryItemErrors.AlreadyRetired));
    }

    [Test]
    public void ChangeStockUnit_WithMovements_ShouldFailWithUnitCannotBeChanged()
    {
        var item = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Thuoc tru sau", Guid.NewGuid(), conversionFactor: 1m).Value;

        item.RecordStockReceipt(10m, 50000m, _now);

        var result = item.ChangeStockUnit(Guid.NewGuid());
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.UnitCannotBeChanged));
    }

    [Test]
    public void ReserveAndReleaseMaterial_OnConsumableMaterial_ShouldUpdateReservedQuantity()
    {
        var item = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Phan Kali", Guid.NewGuid(), conversionFactor: 1m).Value;

        item.RecordStockReceipt(100m, 10000m, _now);
        Assert.That(item.ReservedQuantity, Is.EqualTo(0m));
        Assert.That(item.MaterialAvailableQuantity, Is.EqualTo(100m));

        var reserveResult = item.ReserveMaterial(25m);
        Assert.That(reserveResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.ReservedQuantity, Is.EqualTo(25m));
            Assert.That(item.MaterialAvailableQuantity, Is.EqualTo(75m));
            Assert.That(item.OnHandQuantity, Is.EqualTo(100m));
        });

        var releaseResult = item.ReleaseMaterial(10m);
        Assert.That(releaseResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.ReservedQuantity, Is.EqualTo(15m));
            Assert.That(item.MaterialAvailableQuantity, Is.EqualTo(85m));
        });
    }

    [Test]
    public void ReserveMaterial_WithInvalidQuantityOrOnTool_ShouldFail()
    {
        var material = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Phan Kali", Guid.NewGuid(), conversionFactor: 1m).Value;
        var tool = InventoryItem.CreateReusableTool(
            Guid.NewGuid(), "Keo Cat", Guid.NewGuid()).Value;

        var zeroReserve = material.ReserveMaterial(0m);
        Assert.That(zeroReserve.IsFailure, Is.True);

        var negReserve = material.ReserveMaterial(-5m);
        Assert.That(negReserve.IsFailure, Is.True);

        var toolReserve = tool.ReserveMaterial(10m);
        Assert.That(toolReserve.IsFailure, Is.True);
        Assert.That(toolReserve.Error, Is.EqualTo(InventoryItemErrors.InvalidItemType));
    }

    [Test]
    public void ReleaseMaterial_WithExcessQuantityOrOnTool_ShouldFail()
    {
        var material = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Phan Kali", Guid.NewGuid(), conversionFactor: 1m).Value;
        var tool = InventoryItem.CreateReusableTool(
            Guid.NewGuid(), "Keo Cat", Guid.NewGuid()).Value;

        material.ReserveMaterial(10m);

        var excessRelease = material.ReleaseMaterial(15m);
        Assert.That(excessRelease.IsFailure, Is.True);
        Assert.That(excessRelease.Error, Is.EqualTo(CareTaskErrors.InsufficientMaterialReservation));

        var toolRelease = tool.ReleaseMaterial(5m);
        Assert.That(toolRelease.IsFailure, Is.True);
        Assert.That(toolRelease.Error, Is.EqualTo(InventoryItemErrors.InvalidItemType));
    }

    private static T Valid<T>(Result<T> result)
    {
        Assert.That(result.IsSuccess, Is.True, "Test fixture must be valid.");
        return result.Value;
    }

    [Test]
    public void Reactivate_RetiredItem_ShouldBecomeActive()
    {
        var item = Valid(InventoryItem.CreateConsumableMaterial(Guid.NewGuid(), "Phan Ure", Guid.NewGuid()));
        Assert.That(item.Retire().IsSuccess, Is.True);

        var result = item.Reactivate();

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(item.Status, Is.EqualTo(InventoryItemStatus.Active));
        });
    }

    [Test]
    public void Reactivate_ActiveItem_ShouldFailWithAlreadyActive()
    {
        var item = Valid(InventoryItem.CreateConsumableMaterial(Guid.NewGuid(), "Phan Ure", Guid.NewGuid()));

        var result = item.Reactivate();

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.AlreadyActive));
        });
    }

    [Test]
    public void UpdateDefinition_MaterialWithValidValues_ShouldNormalizeAndApplyEveryField()
    {
        var item = Valid(InventoryItem.CreateConsumableMaterial(Guid.NewGuid(), "Phan Ure", Guid.NewGuid()));
        var newUnitId = Guid.NewGuid();
        var productId = Guid.NewGuid();
        var packageUnitId = Guid.NewGuid();

        var result = item.UpdateDefinition("  Phan NPK  ", newUnitId, productId, packageUnitId, 25m, hasStockMovements: false, hasReceipts: false);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(item.ItemName, Is.EqualTo("Phan NPK"));
            Assert.That(item.StockUnitId, Is.EqualTo(newUnitId));
            Assert.That(item.InputProductId, Is.EqualTo(productId));
            Assert.That(item.PurchasePackageUnitId, Is.EqualTo(packageUnitId));
            Assert.That(item.PurchasePackage, Is.Null);
            Assert.That(item.ConversionFactor, Is.EqualTo(25m));
            Assert.That(item.ItemType, Is.EqualTo(InventoryItemType.ConsumableMaterial));
        });
    }

    [Test]
    public void UpdateDefinition_NoPackageUnitAndNoProduct_ShouldClearMappingAndPackageUnit()
    {
        var unitId = Guid.NewGuid();
        var item = Valid(InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Phan NPK", unitId, 25m, Guid.NewGuid(), purchasePackageUnitId: Guid.NewGuid()));

        var result = item.UpdateDefinition("Phan NPK", unitId, null, null, 1m, hasStockMovements: true, hasReceipts: false);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(item.InputProductId, Is.Null);
            Assert.That(item.PurchasePackageUnitId, Is.Null);
            Assert.That(item.PurchasePackage, Is.Null);
            Assert.That(item.ConversionFactor, Is.EqualTo(1m));
        });
    }

    [Test]
    public void UpdateDefinition_RetiredItem_ShouldFailWithItemRetiredAndKeepValues()
    {
        var unitId = Guid.NewGuid();
        var item = Valid(InventoryItem.CreateConsumableMaterial(Guid.NewGuid(), "Phan Ure", unitId));
        Assert.That(item.Retire().IsSuccess, Is.True);

        var result = item.UpdateDefinition("Phan moi", unitId, null, null, 1m, hasStockMovements: false, hasReceipts: false);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ItemRetired));
            Assert.That(item.ItemName, Is.EqualTo("Phan Ure"));
        });
    }

    [TestCase("")]
    [TestCase("   ")]
    public void UpdateDefinition_BlankName_ShouldFailWithItemNameRequired(string name)
    {
        var unitId = Guid.NewGuid();
        var item = Valid(InventoryItem.CreateConsumableMaterial(Guid.NewGuid(), "Phan Ure", unitId));

        var result = item.UpdateDefinition(name, unitId, null, null, 1m, hasStockMovements: false, hasReceipts: false);

        Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ItemNameRequired));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void UpdateDefinition_NonPositiveConversionFactor_ShouldFailWithInvalidConversionFactor(decimal factor)
    {
        var unitId = Guid.NewGuid();
        var item = Valid(InventoryItem.CreateConsumableMaterial(Guid.NewGuid(), "Phan Ure", unitId));

        var result = item.UpdateDefinition("Phan Ure", unitId, null, null, factor, hasStockMovements: false, hasReceipts: false);

        Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InvalidConversionFactor));
    }

    [Test]
    public void UpdateDefinition_ToolWithProductMapping_ShouldFailWithInvalidItemType()
    {
        var unitId = Guid.NewGuid();
        var tool = Valid(InventoryItem.CreateReusableTool(Guid.NewGuid(), "Keo cat canh", unitId));

        var result = tool.UpdateDefinition("Keo cat canh", unitId, Guid.NewGuid(), null, 1m, hasStockMovements: false, hasReceipts: false);

        Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InvalidItemType));
    }

    [Test]
    public void UpdateDefinition_ToolWithPurchasePackage_ShouldFailWithInvalidItemType()
    {
        var unitId = Guid.NewGuid();
        var tool = Valid(InventoryItem.CreateReusableTool(Guid.NewGuid(), "Keo cat canh", unitId));

        var result = tool.UpdateDefinition("Keo cat canh", unitId, null, Guid.NewGuid(), 1m, hasStockMovements: false, hasReceipts: false);

        Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InvalidItemType));
    }

    [Test]
    public void UpdateDefinition_ToolWithConversionFactorOtherThanOne_ShouldFailWithInvalidItemType()
    {
        var unitId = Guid.NewGuid();
        var tool = Valid(InventoryItem.CreateReusableTool(Guid.NewGuid(), "Keo cat canh", unitId));

        var result = tool.UpdateDefinition("Keo cat canh", unitId, null, null, 10m, hasStockMovements: false, hasReceipts: false);

        Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InvalidItemType));
    }

    [Test]
    public void UpdateDefinition_ToolRenameAndUnitChangeWithoutMovements_ShouldSucceed()
    {
        var tool = Valid(InventoryItem.CreateReusableTool(Guid.NewGuid(), "Keo cat canh", Guid.NewGuid()));
        var newUnitId = Guid.NewGuid();

        var result = tool.UpdateDefinition("Keo cat canh lon", newUnitId, null, null, 1m, hasStockMovements: false, hasReceipts: false);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(tool.ItemName, Is.EqualTo("Keo cat canh lon"));
            Assert.That(tool.StockUnitId, Is.EqualTo(newUnitId));
        });
    }

    [Test]
    public void UpdateDefinition_ChangeUnitWithStockMovements_ShouldFailWithUnitCannotBeChanged()
    {
        var unitId = Guid.NewGuid();
        var item = Valid(InventoryItem.CreateConsumableMaterial(Guid.NewGuid(), "Phan Ure", unitId));

        var result = item.UpdateDefinition("Phan Ure", Guid.NewGuid(), null, null, 1m, hasStockMovements: true, hasReceipts: false);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.UnitCannotBeChanged));
            Assert.That(item.StockUnitId, Is.EqualTo(unitId));
        });
    }

    [Test]
    public void UpdateDefinition_SameUnitWithStockMovements_ShouldSucceed()
    {
        var unitId = Guid.NewGuid();
        var item = Valid(InventoryItem.CreateConsumableMaterial(Guid.NewGuid(), "Phan Ure", unitId));

        var result = item.UpdateDefinition("Phan Ure 46%", unitId, null, Guid.NewGuid(), 50m, hasStockMovements: true, hasReceipts: false);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(item.ItemName, Is.EqualTo("Phan Ure 46%"));
            Assert.That(item.ConversionFactor, Is.EqualTo(50m));
        });
    }

    [Test]
    public void CreateConsumableMaterial_PackageUnitEqualsStockUnitAndFactorNotOne_ReturnsInvalidPackageSize()
    {
        var unitId = Guid.NewGuid();

        var result = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Ure", unitId, 50m, null, unitId);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InvalidPackageSize));
        });
    }

    [Test]
    public void CreateConsumableMaterial_PackageUnitEqualsStockUnitAndFactorOne_Succeeds()
    {
        var unitId = Guid.NewGuid();

        var result = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Ure", unitId, 1m, null, unitId);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.PurchasePackageUnitId, Is.EqualTo(unitId));
            Assert.That(result.Value.ConversionFactor, Is.EqualTo(1m));
        });
    }

    [Test]
    public void CreateConsumableMaterial_WithoutPackageUnitAndFactorNotOne_StillSucceedsForLegacyState()
    {
        var unitId = Guid.NewGuid();

        var result = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Ure", unitId, 25m, null, null);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.PurchasePackageUnitId, Is.Null);
            Assert.That(result.Value.ConversionFactor, Is.EqualTo(25m));
        });
    }

    [Test]
    public void CreateConsumableMaterial_WithPackageUnit_StoresUnitAndFactorAndNoLegacyText()
    {
        var stockUnitId = Guid.NewGuid();
        var packageUnitId = Guid.NewGuid();

        var result = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Ure", stockUnitId, 50m, null, packageUnitId);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.PurchasePackageUnitId, Is.EqualTo(packageUnitId));
            Assert.That(result.Value.ConversionFactor, Is.EqualTo(50m));
            Assert.That(result.Value.PurchasePackage, Is.Null);
        });
    }

    [TestCase("  Ure   bao  ", "Ure bao")]
    [TestCase("Ure\t\tbao", "Ure bao")]
    [TestCase("Ure bao", "Ure bao")]
    public void NormalizeItemName_CollapsesInnerWhitespaceAndTrims(string input, string expected)
    {
        Assert.That(InventoryItem.NormalizeItemName(input), Is.EqualTo(expected));
    }

    [Test]
    public void CreateConsumableMaterial_NormalizesWhitespaceInName()
    {
        var result = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "  Ure   bao  ", Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.ItemName, Is.EqualTo("Ure bao"));
        });
    }

    [Test]
    public void UpdateDefinition_FactorChangeAfterReceipt_ReturnsConversionFactorLockedAndKeepsValues()
    {
        var unitId = Guid.NewGuid();
        var packageUnitId = Guid.NewGuid();
        var item = Valid(InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Ure", unitId, 25m, null, packageUnitId));

        var result = item.UpdateDefinition(
            "Ure", unitId, null, packageUnitId, 50m, hasStockMovements: true, hasReceipts: true);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ConversionFactorLocked));
            Assert.That(item.ConversionFactor, Is.EqualTo(25m));
        });
    }

    [Test]
    public void UpdateDefinition_SameFactorAfterReceipt_ChangesPackageUnitAndClearsLegacyText()
    {
        var unitId = Guid.NewGuid();
        var oldPackageUnitId = Guid.NewGuid();
        var newPackageUnitId = Guid.NewGuid();
        var item = Valid(InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Ure", unitId, 25m, null, oldPackageUnitId));

        var result = item.UpdateDefinition(
            "Ure", unitId, null, newPackageUnitId, 25m, hasStockMovements: true, hasReceipts: true);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(item.PurchasePackageUnitId, Is.EqualTo(newPackageUnitId));
            Assert.That(item.PurchasePackage, Is.Null);
            Assert.That(item.ConversionFactor, Is.EqualTo(25m));
        });
    }

    [Test]
    public void UpdateDefinition_FactorChangeWithoutReceipt_Succeeds()
    {
        var unitId = Guid.NewGuid();
        var packageUnitId = Guid.NewGuid();
        var item = Valid(InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Ure", unitId, 25m, null, packageUnitId));

        var result = item.UpdateDefinition(
            "Ure", unitId, null, packageUnitId, 50m, hasStockMovements: true, hasReceipts: false);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(item.ConversionFactor, Is.EqualTo(50m));
        });
    }

    [Test]
    public void UpdateDefinition_ToolWithPackageUnit_ReturnsInvalidItemType()
    {
        var unitId = Guid.NewGuid();
        var tool = Valid(InventoryItem.CreateReusableTool(Guid.NewGuid(), "Keo", unitId));

        var result = tool.UpdateDefinition(
            "Keo", unitId, null, Guid.NewGuid(), 1m, hasStockMovements: false, hasReceipts: false);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InvalidItemType));
        });
    }

    [Test]
    public void UpdateDefinition_PackageUnitEqualsStockUnitAndFactorNotOne_ReturnsInvalidPackageSize()
    {
        var unitId = Guid.NewGuid();
        var item = Valid(InventoryItem.CreateConsumableMaterial(Guid.NewGuid(), "Ure", unitId));

        var result = item.UpdateDefinition(
            "Ure", unitId, null, unitId, 50m, hasStockMovements: false, hasReceipts: false);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InvalidPackageSize));
        });
    }

    [Test]
    public void UpdateDefinition_UnitChangeAndFactorChangeAfterReceipts_ReturnsUnitCannotBeChangedFirst()
    {
        var unitId = Guid.NewGuid();
        var packageUnitId = Guid.NewGuid();
        var item = Valid(InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Ure", unitId, 25m, null, packageUnitId));

        var result = item.UpdateDefinition(
            "Ure", Guid.NewGuid(), null, packageUnitId, 50m, hasStockMovements: true, hasReceipts: true);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.UnitCannotBeChanged));
        });
    }

    [Test]
    public void RecordStockReceipt_WithoutPackageOverride_UsesDefaultFactorAndStoresIt()
    {
        var stockUnitId = Guid.NewGuid();
        var packageUnitId = Guid.NewGuid();
        var item = Valid(InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Ure", stockUnitId, 25m, null, packageUnitId));

        var result = item.RecordStockReceipt(2m, 500000m, _now);

        Assert.That(result.IsSuccess, Is.True);
        var movement = item.Movements.Single();
        Assert.Multiple(() =>
        {
            Assert.That(movement.Quantity, Is.EqualTo(50m));
            Assert.That(movement.UnitPrice, Is.EqualTo(20000m));
            Assert.That(movement.Amount, Is.EqualTo(1000000m));
            Assert.That(movement.QuantityPerPackage, Is.EqualTo(25m));
            Assert.That(movement.PackageUnitId, Is.EqualTo(packageUnitId));
            Assert.That(item.OnHandQuantity, Is.EqualTo(50m));
            Assert.That(item.WeightedAverageCost, Is.EqualTo(20000m));
        });
    }

    [Test]
    public void RecordStockReceipt_LegacyItemWithoutPackageUnit_StoresFactorAndNullUnit()
    {
        var item = Valid(InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Ure", Guid.NewGuid(), 25m, null, null));

        var result = item.RecordStockReceipt(2m, 500000m, _now);

        Assert.That(result.IsSuccess, Is.True);
        var movement = item.Movements.Single();
        Assert.Multiple(() =>
        {
            Assert.That(movement.QuantityPerPackage, Is.EqualTo(25m));
            Assert.That(movement.PackageUnitId, Is.Null);
        });
    }

    [Test]
    public void RecordStockReceipt_WithPackageOverride_ConvertsByOverrideAndStoresIt()
    {
        var stockUnitId = Guid.NewGuid();
        var defaultPackageUnitId = Guid.NewGuid();
        var bag50UnitId = Guid.NewGuid();
        var item = Valid(InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Ure", stockUnitId, 25m, null, defaultPackageUnitId));

        var result = item.RecordStockReceipt(
            3m, 900000m, _now, quantityPerPackage: 50m, packageUnitId: bag50UnitId);

        Assert.That(result.IsSuccess, Is.True);
        var movement = item.Movements.Single();
        Assert.Multiple(() =>
        {
            Assert.That(movement.Quantity, Is.EqualTo(150m));
            Assert.That(movement.UnitPrice, Is.EqualTo(18000m));
            Assert.That(movement.Amount, Is.EqualTo(2700000m));
            Assert.That(movement.QuantityPerPackage, Is.EqualTo(50m));
            Assert.That(movement.PackageUnitId, Is.EqualTo(bag50UnitId));
            Assert.That(item.OnHandQuantity, Is.EqualTo(150m));
            Assert.That(item.ConversionFactor, Is.EqualTo(25m));
        });
    }

    [Test]
    public void RecordStockReceipt_OverrideAfterStock_ComputesWeightedAverageInStockUnit()
    {
        var stockUnitId = Guid.NewGuid();
        var defaultPackageUnitId = Guid.NewGuid();
        var bag50UnitId = Guid.NewGuid();
        var item = Valid(InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Ure", stockUnitId, 25m, null, defaultPackageUnitId));

        Assert.That(item.RecordStockReceipt(2m, 500000m, _now).IsSuccess, Is.True);

        var result = item.RecordStockReceipt(
            3m, 900000m, _now.AddDays(1), quantityPerPackage: 50m, packageUnitId: bag50UnitId);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(item.OnHandQuantity, Is.EqualTo(200m));
            Assert.That(item.WeightedAverageCost, Is.EqualTo(18500m));
        });
    }

    [TestCase(true)]
    [TestCase(false)]
    public void RecordStockReceipt_OnlyOneOverrideField_ReturnsInvalidPackageSizeWithoutMovement(bool supplyQuantityPerPackage)
    {
        var item = Valid(InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Ure", Guid.NewGuid(), 25m, null, Guid.NewGuid()));

        decimal? quantityPerPackage = supplyQuantityPerPackage ? 50m : null;
        Guid? packageUnitId = supplyQuantityPerPackage ? null : Guid.NewGuid();

        var result = item.RecordStockReceipt(
            2m, 500000m, _now, quantityPerPackage: quantityPerPackage, packageUnitId: packageUnitId);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InvalidPackageSize));
            Assert.That(item.Movements, Is.Empty);
            Assert.That(item.OnHandQuantity, Is.EqualTo(0m));
        });
    }

    [Test]
    public void RecordStockReceipt_OverrideUnitEqualsStockUnitNotOne_ReturnsInvalidPackageSize()
    {
        var stockUnitId = Guid.NewGuid();
        var item = Valid(InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Ure", stockUnitId, 25m, null, Guid.NewGuid()));

        var result = item.RecordStockReceipt(
            2m, 500000m, _now, quantityPerPackage: 50m, packageUnitId: stockUnitId);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InvalidPackageSize));
            Assert.That(item.Movements, Is.Empty);
        });
    }

    [TestCase(0)]
    [TestCase(-5)]
    public void RecordStockReceipt_OverrideFactorNotPositive_ReturnsInvalidConversionFactor(decimal quantityPerPackage)
    {
        var item = Valid(InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Ure", Guid.NewGuid(), 25m, null, Guid.NewGuid()));

        var result = item.RecordStockReceipt(
            2m, 500000m, _now, quantityPerPackage: quantityPerPackage, packageUnitId: Guid.NewGuid());

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InvalidConversionFactor));
            Assert.That(item.Movements, Is.Empty);
        });
    }

    [Test]
    public void RecordStockReceipt_OverrideWithStockUnitAndOne_Succeeds()
    {
        var stockUnitId = Guid.NewGuid();
        var item = Valid(InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(), "Ure", stockUnitId, 25m, null, Guid.NewGuid()));

        var result = item.RecordStockReceipt(
            3m, 20000m, _now, quantityPerPackage: 1m, packageUnitId: stockUnitId);

        Assert.That(result.IsSuccess, Is.True);
        var movement = item.Movements.Single();
        Assert.Multiple(() =>
        {
            Assert.That(movement.Quantity, Is.EqualTo(3m));
            Assert.That(movement.QuantityPerPackage, Is.EqualTo(1m));
            Assert.That(movement.PackageUnitId, Is.EqualTo(stockUnitId));
            Assert.That(item.OnHandQuantity, Is.EqualTo(3m));
        });
    }
}
