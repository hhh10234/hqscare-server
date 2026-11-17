using System.Globalization;
using System.Reflection;
using HQSCare.Application.Features.InventoryItems.Commands.RecordToolStatusChange;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.InventoryItems;

[TestFixture]
public class ToolStatusChangeRulesTests
{
    private static InventoryItem CreateTool(decimal available = 0m, decimal damaged = 0m, decimal lost = 0m, decimal retired = 0m)
    {
        var factoryResult = InventoryItem.CreateReusableTool(
            Guid.NewGuid(),
            "Pruning Shears",
            Guid.NewGuid());
        Assert.That(factoryResult.IsSuccess, Is.True);
        var item = factoryResult.Value;

        if (available != 0m)
        {
            SetProperty(item, nameof(InventoryItem.AvailableQuantity), available);
        }

        if (damaged != 0m)
        {
            SetProperty(item, nameof(InventoryItem.DamagedQuantity), damaged);
        }

        if (lost != 0m)
        {
            SetProperty(item, nameof(InventoryItem.LostQuantity), lost);
        }

        if (retired != 0m)
        {
            SetProperty(item, nameof(InventoryItem.RetiredQuantity), retired);
        }

        return item;
    }

    private static void SetProperty<T>(object target, string propertyName, T value)
    {
        typeof(InventoryItem).GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance)!
            .SetValue(target, value);
    }

    [Test]
    public void Validate_WhenItemIsNull_ThrowsArgumentNullException()
    {
        Assert.That(() => ToolStatusChangeRules.Validate(null!, ToolStatus.Available, ToolStatus.Damaged, 1), Throws.ArgumentNullException);
    }

    [Test]
    public void Validate_WithinRange_ReturnsSuccess()
    {
        var item = CreateTool(available: 5m, damaged: 0m);

        var result = ToolStatusChangeRules.Validate(item, ToolStatus.Available, ToolStatus.Damaged, 2);

        Assert.That(result.IsSuccess, Is.True);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void Validate_QuantityNotPositive_ReturnsInvalidToolQuantity(int quantity)
    {
        var item = CreateTool(available: 5m, damaged: 0m);

        var result = ToolStatusChangeRules.Validate(item, ToolStatus.Available, ToolStatus.Damaged, quantity);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.InvalidToolQuantity));
        });
    }

    [Test]
    public void Validate_DestinationPlusQuantityAtMax_ReturnsSuccess()
    {
        var item = CreateTool(available: 10m, damaged: ToolStatusChangeRules.MaxDecimal184 - 3m);

        var result = ToolStatusChangeRules.Validate(item, ToolStatus.Available, ToolStatus.Damaged, 3);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public void Validate_DestinationPlusQuantityAboveMax_ReturnsOutOfRange()
    {
        var item = CreateTool(available: 10m, damaged: ToolStatusChangeRules.MaxDecimal184 - 2m);

        var result = ToolStatusChangeRules.Validate(item, ToolStatus.Available, ToolStatus.Damaged, 3);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ToolStatusValueOutOfRange));
        });
    }

    [TestCase("-1")]
    [TestCase("1.00001")]
    [TestCase("100000000000000")]
    public void Validate_SourcePoolOutOfRange_ReturnsOutOfRange(string poolStr)
    {
        var poolValue = decimal.Parse(poolStr, CultureInfo.InvariantCulture);
        var item = CreateTool(available: poolValue);

        var result = ToolStatusChangeRules.Validate(item, ToolStatus.Available, ToolStatus.Damaged, 1);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ToolStatusValueOutOfRange));
        });
    }

    [TestCase("-1")]
    [TestCase("1.00001")]
    [TestCase("100000000000000")]
    public void Validate_DestinationPoolOutOfRange_ReturnsOutOfRange(string poolStr)
    {
        var poolValue = decimal.Parse(poolStr, CultureInfo.InvariantCulture);
        var item = CreateTool(available: 10m, damaged: poolValue);

        var result = ToolStatusChangeRules.Validate(item, ToolStatus.Available, ToolStatus.Damaged, 1);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ToolStatusValueOutOfRange));
        });
    }

    [Test]
    public void Validate_FractionalPoolWithinScale_ReturnsSuccess()
    {
        var item = CreateTool(available: 2.5m, lost: 0m);

        var result = ToolStatusChangeRules.Validate(item, ToolStatus.Available, ToolStatus.Lost, 1);

        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public void Validate_SourceSmallerThanQuantity_ReturnsSuccess()
    {
        var item = CreateTool(available: 1m, damaged: 0m);

        var result = ToolStatusChangeRules.Validate(item, ToolStatus.Available, ToolStatus.Damaged, 5);

        Assert.That(result.IsSuccess, Is.True);
    }

    [TestCase(ToolStatus.Available)]
    [TestCase(ToolStatus.Damaged)]
    [TestCase(ToolStatus.Lost)]
    [TestCase(ToolStatus.Retired)]
    public void Validate_EachSupportedPool_ReadsMatchingProperty(ToolStatus destinationStatus)
    {
        var item = CreateTool();
        string propName = destinationStatus switch
        {
            ToolStatus.Available => nameof(InventoryItem.AvailableQuantity),
            ToolStatus.Damaged => nameof(InventoryItem.DamagedQuantity),
            ToolStatus.Lost => nameof(InventoryItem.LostQuantity),
            ToolStatus.Retired => nameof(InventoryItem.RetiredQuantity),
            _ => throw new ArgumentOutOfRangeException(nameof(destinationStatus))
        };
        SetProperty(item, propName, ToolStatusChangeRules.MaxDecimal184);

        var fromStatus = destinationStatus == ToolStatus.Available ? ToolStatus.Damaged : ToolStatus.Available;
        var result = ToolStatusChangeRules.Validate(item, fromStatus, destinationStatus, 1);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(InventoryItemErrors.ToolStatusValueOutOfRange));
        });
    }

    [Test]
    public void Validate_ReservedStatus_Throws()
    {
        var item = CreateTool(available: 10m);

        Assert.Multiple(() =>
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                ToolStatusChangeRules.Validate(item, ToolStatus.Reserved, ToolStatus.Damaged, 1));

            Assert.Throws<ArgumentOutOfRangeException>(() =>
                ToolStatusChangeRules.Validate(item, ToolStatus.Available, ToolStatus.Reserved, 1));
        });
    }
}
