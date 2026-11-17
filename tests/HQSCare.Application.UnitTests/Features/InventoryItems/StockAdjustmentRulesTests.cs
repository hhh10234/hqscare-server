using System.Globalization;
using System.Reflection;
using HQSCare.Application.Features.InventoryItems.Commands.RecordStockAdjustment;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class StockAdjustmentRulesTests
{
    private static InventoryItem CreateMaterial(decimal onHand = 0m, decimal? wac = null)
    {
        var factoryResult = InventoryItem.CreateConsumableMaterial(
            Guid.NewGuid(),
            "Fertilizer",
            Guid.NewGuid());
        Assert.That(factoryResult.IsSuccess, Is.True);
        var item = factoryResult.Value;

        if (onHand != 0m)
        {
            SetProperty(item, nameof(InventoryItem.OnHandQuantity), onHand);
        }

        if (wac.HasValue)
        {
            SetProperty(item, nameof(InventoryItem.WeightedAverageCost), wac);
        }

        return item;
    }

    private static void SetProperty<T>(object target, string propertyName, T value)
    {
        typeof(InventoryItem).GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)!
            .SetValue(target, value);
    }

    private static void AssertItemUnchanged(InventoryItem item, decimal expectedOnHand = 0m, decimal? expectedWac = null)
    {
        Assert.Multiple(() =>
        {
            Assert.That(item.OnHandQuantity, Is.EqualTo(expectedOnHand));
            Assert.That(item.WeightedAverageCost, Is.EqualTo(expectedWac));
            Assert.That(item.Movements, Is.Empty);
        });
    }

    [Test]
    public void Validate_WhenItemIsNull_ThrowsArgumentNullException()
    {
        Assert.That(() => StockAdjustmentRules.Validate(null!, 10m), Throws.ArgumentNullException);
    }

    [TestCase("-0.0001")]
    [TestCase("100000000000000")]
    [TestCase("1.23456")]
    public void Validate_WhenPhysicalQuantityOutOfRange_ReturnsOutOfRange(string quantityStr)
    {
        var item = CreateMaterial();
        var physicalQuantity = decimal.Parse(quantityStr, CultureInfo.InvariantCulture);

        var result = StockAdjustmentRules.Validate(item, physicalQuantity);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.AdjustmentValueOutOfRange));
            AssertItemUnchanged(item);
        });
    }

    [TestCase("100000000000000")]
    [TestCase("-100000000000000")]
    [TestCase("1.00001")]
    public void Validate_WhenCurrentOnHandOutOfRange_ReturnsOutOfRange(string onHandStr)
    {
        var onHand = decimal.Parse(onHandStr, CultureInfo.InvariantCulture);
        var item = CreateMaterial(onHand: onHand);

        var result = StockAdjustmentRules.Validate(item, 10m);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.AdjustmentValueOutOfRange));
            AssertItemUnchanged(item, expectedOnHand: onHand);
        });
    }

    [Test]
    public void Validate_WhenAbsoluteDeltaExceedsMax_ReturnsOutOfRange()
    {
        var item = CreateMaterial(onHand: StockAdjustmentRules.MinSignedDecimal184);

        var result = StockAdjustmentRules.Validate(item, 1m);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.AdjustmentValueOutOfRange));
            AssertItemUnchanged(item, expectedOnHand: StockAdjustmentRules.MinSignedDecimal184);
        });
    }

    [Test]
    public void Validate_WhenValuedAmountExceedsMax_ReturnsOutOfRange_WithoutOverflow()
    {
        var item = CreateMaterial(onHand: 0m, wac: StockAdjustmentRules.MaxDecimal184);

        var result = StockAdjustmentRules.Validate(item, StockAdjustmentRules.MaxDecimal184);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.AdjustmentValueOutOfRange));
            AssertItemUnchanged(item, expectedOnHand: 0m, expectedWac: StockAdjustmentRules.MaxDecimal184);
        });
    }

    [TestCase("-1")]
    [TestCase("1.00001")]
    public void Validate_WhenWacOutOfRangeAndDeltaPositive_ReturnsOutOfRange(string wacStr)
    {
        var wac = decimal.Parse(wacStr, CultureInfo.InvariantCulture);
        var item = CreateMaterial(onHand: 0m, wac: wac);

        var result = StockAdjustmentRules.Validate(item, 1m);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.AdjustmentValueOutOfRange));
            AssertItemUnchanged(item, expectedOnHand: 0m, expectedWac: wac);
        });
    }

    [TestCase(10)]
    [TestCase(4)]
    public void Validate_WhenDeltaNotPositive_IgnoresWacRange_Succeeds(int physicalQuantity)
    {
        var item = CreateMaterial(onHand: 10m, wac: StockAdjustmentRules.MaxDecimal184);

        var result = StockAdjustmentRules.Validate(item, physicalQuantity);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            AssertItemUnchanged(item, expectedOnHand: 10m, expectedWac: StockAdjustmentRules.MaxDecimal184);
        });
    }

    [Test]
    public void Validate_WhenDeltaPositiveAndWacNull_Succeeds()
    {
        var item = CreateMaterial(onHand: 0m, wac: null);

        var result = StockAdjustmentRules.Validate(item, StockAdjustmentRules.MaxDecimal184);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            AssertItemUnchanged(item, expectedOnHand: 0m, expectedWac: null);
        });
    }

    [Test]
    public void Validate_AmountBoundary_Succeeds()
    {
        var item = CreateMaterial(onHand: 0m, wac: 0.0001m);

        var result = StockAdjustmentRules.Validate(item, StockAdjustmentRules.MaxDecimal184);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            AssertItemUnchanged(item, expectedOnHand: 0m, expectedWac: 0.0001m);
        });
    }

    [Test]
    public void Validate_FromMaxNegativeOnHandToZero_Succeeds()
    {
        var item = CreateMaterial(onHand: StockAdjustmentRules.MinSignedDecimal184);

        var result = StockAdjustmentRules.Validate(item, 0m);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            AssertItemUnchanged(item, expectedOnHand: StockAdjustmentRules.MinSignedDecimal184);
        });
    }
}
