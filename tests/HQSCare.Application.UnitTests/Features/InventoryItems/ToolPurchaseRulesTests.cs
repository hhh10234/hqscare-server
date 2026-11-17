using System.Globalization;
using System.Reflection;
using HQSCare.Application.Features.InventoryItems.Commands.RecordToolPurchase;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class ToolPurchaseRulesTests
{
    private static readonly DateTimeOffset FixedPurchasedAt = new(2026, 11, 9, 8, 0, 0, TimeSpan.Zero);

    private static InventoryItem CreateTool(decimal availableQuantity = 0m)
    {
        var factoryResult = InventoryItem.CreateReusableTool(
            Guid.NewGuid(),
            "Pruning Shears",
            Guid.NewGuid());
        Assert.That(factoryResult.IsSuccess, Is.True);
        var item = factoryResult.Value;

        if (availableQuantity != 0m)
        {
            SetProperty(item, nameof(InventoryItem.AvailableQuantity), availableQuantity);
        }

        return item;
    }

    private static void SetProperty<T>(object target, string propertyName, T value)
    {
        typeof(InventoryItem).GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)!
            .SetValue(target, value);
    }

    private static void AssertItemUnchanged(InventoryItem item, decimal expectedAvailable = 0m)
    {
        Assert.Multiple(() =>
        {
            Assert.That(item.AvailableQuantity, Is.EqualTo(expectedAvailable));
            Assert.That(item.OnHandQuantity, Is.EqualTo(0m));
            Assert.That(item.ReservedQuantity, Is.EqualTo(0m));
            Assert.That(item.DamagedQuantity, Is.EqualTo(0m));
            Assert.That(item.LostQuantity, Is.EqualTo(0m));
            Assert.That(item.RetiredQuantity, Is.EqualTo(0m));
            Assert.That(item.WeightedAverageCost, Is.Null);
            Assert.That(item.Movements, Is.Empty);
        });
    }

    [Test]
    public void Validate_WhenItemIsNull_ThrowsArgumentNullException()
    {
        Assert.That(() => ToolPurchaseRules.Validate(null!, 5, 1000m), Throws.ArgumentNullException);
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(-100)]
    public void Validate_WhenQuantityZeroOrNegative_ReturnsInvalidToolQuantity_AndItemUnchanged(int quantity)
    {
        var item = CreateTool();

        var result = ToolPurchaseRules.Validate(item, quantity, 1000m);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InvalidToolQuantity));
            AssertItemUnchanged(item);
        });
    }

    [TestCase("-0.01")]
    [TestCase("-100")]
    public void Validate_WhenAmountNegative_ReturnsInvalidToolPrice_AndItemUnchanged(string amountStr)
    {
        var item = CreateTool();
        var amount = decimal.Parse(amountStr, CultureInfo.InvariantCulture);

        var result = ToolPurchaseRules.Validate(item, 5, amount);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InvalidToolPrice));
            AssertItemUnchanged(item);
        });
    }

    [TestCase("10000000000000000.00")]
    [TestCase("10000000000000000")]
    public void Validate_WhenAmountExceedsMaxAmount_ReturnsToolPurchaseValueOutOfRange_AndItemUnchanged(string amountStr)
    {
        var item = CreateTool();
        var amount = decimal.Parse(amountStr, CultureInfo.InvariantCulture);

        var result = ToolPurchaseRules.Validate(item, 5, amount);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ToolPurchaseValueOutOfRange));
            AssertItemUnchanged(item);
        });
    }

    [TestCase("10.001")]
    [TestCase("0.001")]
    [TestCase("100.999")]
    public void Validate_WhenAmountHasMoreThanTwoDecimals_ReturnsToolPurchaseValueOutOfRange_AndItemUnchanged(string amountStr)
    {
        var item = CreateTool();
        var amount = decimal.Parse(amountStr, CultureInfo.InvariantCulture);

        var result = ToolPurchaseRules.Validate(item, 5, amount);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ToolPurchaseValueOutOfRange));
            AssertItemUnchanged(item);
        });
    }

    [TestCase("-0.0001")]
    [TestCase("100000000000000.0000")]
    [TestCase("1.00001")]
    public void Validate_WhenCurrentAvailableQuantityInvalidOrOutOfRange_ReturnsToolPurchaseValueOutOfRange_AndItemUnchanged(string availableStr)
    {
        var available = decimal.Parse(availableStr, CultureInfo.InvariantCulture);
        var item = CreateTool(available);

        var result = ToolPurchaseRules.Validate(item, 5, 1000m);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ToolPurchaseValueOutOfRange));
            Assert.That(item.AvailableQuantity, Is.EqualTo(available));
            Assert.That(item.Movements, Is.Empty);
        });
    }

    [Test]
    public void Validate_WhenProjectedAvailableExceedsMaxDecimal184_ReturnsToolPurchaseValueOutOfRange_AndItemUnchanged()
    {
        var item = CreateTool(ToolPurchaseRules.MaxDecimal184);

        var result = ToolPurchaseRules.Validate(item, 1, 1000m);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ToolPurchaseValueOutOfRange));
            Assert.That(item.AvailableQuantity, Is.EqualTo(ToolPurchaseRules.MaxDecimal184));
            Assert.That(item.Movements, Is.Empty);
        });
    }

    [Test]
    public void Validate_ProjectedAvailableBoundary_AtMaxDecimal184_Succeeds()
    {
        var item = CreateTool(ToolPurchaseRules.MaxDecimal184 - 100m);

        var result = ToolPurchaseRules.Validate(item, 100, 1000m);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo(10m));
            Assert.That(item.AvailableQuantity, Is.EqualTo(ToolPurchaseRules.MaxDecimal184 - 100m));
            Assert.That(item.Movements, Is.Empty);
        });
    }

    [Test]
    public void Validate_WhenMaxAmountWithQuantityOne_CausesUnitPriceOverflow_ReturnsToolPurchaseValueOutOfRange_AndItemUnchanged()
    {
        var item = CreateTool();
        var maxAmount = ToolPurchaseRules.MaxAmount;

        var result = ToolPurchaseRules.Validate(item, 1, maxAmount);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ToolPurchaseValueOutOfRange));
            AssertItemUnchanged(item);
        });
    }

    [Test]
    public void Validate_WhenDecimal182MaxWithQuantity100_RawPriceAtBoundary_Succeeds()
    {
        var item = CreateTool();
        var maxAmount = ToolPurchaseRules.MaxAmount;
        const int quantity = 100;

        var result = ToolPurchaseRules.Validate(item, quantity, maxAmount);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo(ToolPurchaseRules.MaxDecimal184));
            AssertItemUnchanged(item);
        });

        var domainResult = item.RecordToolPurchase(quantity, result.Value, FixedPurchasedAt);
        Assert.That(domainResult.IsSuccess, Is.True);
        Assert.That(item.Movements.Last().Amount, Is.EqualTo(maxAmount));
    }

    [Test]
    public void Validate_SuccessZeroAmount_ReturnsZeroUnitPrice()
    {
        var item = CreateTool();

        var result = ToolPurchaseRules.Validate(item, 5, 0m);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo(0m));
            AssertItemUnchanged(item);
        });

        var domainResult = item.RecordToolPurchase(5, result.Value, FixedPurchasedAt);
        Assert.That(domainResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.Movements.Last().Amount, Is.EqualTo(0m));
            Assert.That(item.Movements.Last().UnitPrice, Is.EqualTo(0m));
            Assert.That(item.AvailableQuantity, Is.EqualTo(5m));
        });
    }

    [Test]
    public void Validate_SuccessQuantity3Total100000_RawPriceNotPrematurelyRounded_DomainTotalPreserved()
    {
        var item = CreateTool();
        const int quantity = 3;
        const decimal amount = 100000m;

        var result = ToolPurchaseRules.Validate(item, quantity, amount);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.Not.EqualTo(33333.3333m), "Raw unit price must not be prematurely rounded to 4 decimals.");
            AssertItemUnchanged(item);
        });

        var domainResult = item.RecordToolPurchase(quantity, result.Value, FixedPurchasedAt);
        Assert.That(domainResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.Movements.Last().Amount, Is.EqualTo(amount), "Domain total must preserve original 100000m amount.");
            Assert.That(item.AvailableQuantity, Is.EqualTo(3m));
        });
    }

    [Test]
    public void Validate_SuccessTinyAmountOver200_Succeeds_AndPreservesDomainTotal()
    {
        var item = CreateTool();
        const int quantity = 200;
        const decimal amount = 0.01m;

        var result = ToolPurchaseRules.Validate(item, quantity, amount);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo(0.00005m));
            AssertItemUnchanged(item);
        });

        var domainResult = item.RecordToolPurchase(quantity, result.Value, FixedPurchasedAt);
        Assert.That(domainResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.Movements.Last().Amount, Is.EqualTo(amount));
            Assert.That(item.AvailableQuantity, Is.EqualTo(200m));
        });
    }

    [Test]
    public void Validate_SuccessTinyAmountOverIntMax_Succeeds_AndPreservesDomainTotal()
    {
        var item = CreateTool();
        const int quantity = int.MaxValue;
        const decimal amount = 0.01m;

        var result = ToolPurchaseRules.Validate(item, quantity, amount);

        Assert.That(result.IsSuccess, Is.True);
        AssertItemUnchanged(item);

        var domainResult = item.RecordToolPurchase(quantity, result.Value, FixedPurchasedAt);
        Assert.That(domainResult.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.Movements.Last().Amount, Is.EqualTo(amount));
            Assert.That(item.AvailableQuantity, Is.EqualTo((decimal)int.MaxValue));
        });
    }
}
