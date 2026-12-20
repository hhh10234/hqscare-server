using HQSCare.Application.Features.InventoryItems.Contracts;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class InventoryItemDtoTests
{
    [Test]
    public void ParameterlessConstructor_ShouldInitializeDefaultValuesAndAllowPropertySetting()
    {
        var id = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var unitId = Guid.NewGuid();
        var packageUnitId = Guid.NewGuid();

        var dto = new LocalInventoryItemResponse
        {
            Id = id,
            MemberOrchardId = orchardId,
            ItemType = InventoryItemType.ConsumableMaterial,
            ItemName = "Organic Fertilizer",
            StockUnitId = unitId,
            StockUnitCode = "BAG",
            StockUnitName = "Bag 50kg",
            ConversionFactor = 1.5000m,
            PurchasePackage = "Bag 50kg",
            PurchasePackageUnitId = packageUnitId,
            OnHandQuantity = 100m,
            ReservedQuantity = 20m,
            AvailableQuantity = 80m,
            MaterialAvailableQuantity = 80m,
            Status = InventoryItemStatus.Active,
            RowVersion = "AAAAAAAAB9M="
        };

        Assert.Multiple(() =>
        {
            Assert.That(dto.Id, Is.EqualTo(id));
            Assert.That(dto.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(dto.ItemType, Is.EqualTo(InventoryItemType.ConsumableMaterial));
            Assert.That(dto.ItemName, Is.EqualTo("Organic Fertilizer"));
            Assert.That(dto.StockUnitId, Is.EqualTo(unitId));
            Assert.That(dto.StockUnitCode, Is.EqualTo("BAG"));
            Assert.That(dto.StockUnitName, Is.EqualTo("Bag 50kg"));
            Assert.That(dto.ConversionFactor, Is.EqualTo(1.5000m));
            Assert.That(dto.PurchasePackage, Is.EqualTo("Bag 50kg"));
            Assert.That(dto.PurchasePackageUnitId, Is.EqualTo(packageUnitId));
            Assert.That(dto.OnHandQuantity, Is.EqualTo(100m));
            Assert.That(dto.ReservedQuantity, Is.EqualTo(20m));
            Assert.That(dto.AvailableQuantity, Is.EqualTo(80m));
            Assert.That(dto.MaterialAvailableQuantity, Is.EqualTo(80m));
            Assert.That(dto.Status, Is.EqualTo(InventoryItemStatus.Active));
            Assert.That(dto.RowVersion, Is.EqualTo("AAAAAAAAB9M="));
        });
    }

    [Test]
    public void ParameterizedConstructor_WithLazyRowVersionProvider_ShouldEvaluateLazily()
    {
        var id = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var unitId = Guid.NewGuid();
        var evaluatedCount = 0;
        var token = "AAAAAAAAB9M=";

        var dto = new LocalInventoryItemResponse(
            id,
            orchardId,
            InventoryItemType.ReusableTool,
            "Pruning Shears",
            unitId,
            "PCS",
            "Piece",
            1.0m,
            null,
            null,
            0m,
            0m,
            0m,
            0m,
            InventoryItemStatus.Active,
            rowVersionProvider: () =>
            {
                evaluatedCount++;
                return token;
            });

        Assert.Multiple(() =>
        {
            Assert.That(evaluatedCount, Is.EqualTo(0), "RowVersion provider must not be evaluated at instantiation.");
            Assert.That(dto.Id, Is.EqualTo(id));
            Assert.That(dto.MemberOrchardId, Is.EqualTo(orchardId));
            Assert.That(dto.ItemType, Is.EqualTo(InventoryItemType.ReusableTool));
            Assert.That(dto.ItemName, Is.EqualTo("Pruning Shears"));
            Assert.That(dto.StockUnitId, Is.EqualTo(unitId));
            Assert.That(dto.StockUnitCode, Is.EqualTo("PCS"));
            Assert.That(dto.StockUnitName, Is.EqualTo("Piece"));
            Assert.That(dto.ConversionFactor, Is.EqualTo(1.0m));
            Assert.That(dto.PurchasePackage, Is.Null);
            Assert.That(dto.PurchasePackageUnitId, Is.Null);
            Assert.That(dto.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(dto.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(dto.AvailableQuantity, Is.EqualTo(0m));
            Assert.That(dto.MaterialAvailableQuantity, Is.EqualTo(0m));
            Assert.That(dto.Status, Is.EqualTo(InventoryItemStatus.Active));
            Assert.That(dto.RowVersion, Is.EqualTo(token));
            Assert.That(evaluatedCount, Is.EqualTo(1));
        });
    }

    [Test]
    public void ParameterizedConstructor_WithStringRowVersion_ShouldInitializeCorrectly()
    {
        var id = Guid.NewGuid();
        var orchardId = Guid.NewGuid();
        var unitId = Guid.NewGuid();
        var packageUnitId = Guid.NewGuid();
        var token = "AAAAAAAAB9M=";

        var dto = new LocalInventoryItemResponse(
            id,
            orchardId,
            InventoryItemType.ConsumableMaterial,
            "Fertilizer",
            unitId,
            "BAG",
            "Bag",
            1.0m,
            null,
            packageUnitId,
            0m,
            0m,
            0m,
            0m,
            InventoryItemStatus.Active,
            rowVersion: token);

        Assert.Multiple(() =>
        {
            Assert.That(dto.PurchasePackageUnitId, Is.EqualTo(packageUnitId));
            Assert.That(dto.RowVersion, Is.EqualTo(token));
        });
    }
}
