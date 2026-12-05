using HQSCare.Domain.Entities;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class CooperativeReceiptTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 3, 0, 0, 0, TimeSpan.Zero);

    private static InventoryItem CreateItem(decimal factor = 1m)
    {
        var result = InventoryItem.CreateConsumableMaterial(Guid.NewGuid(), "Material", Guid.NewGuid(), factor);
        Assert.That(result.IsSuccess, Is.True);
        return result.Value;
    }

    [Test]
    public void RecordReceipt_PackageUnit_ConvertsQuantityAndCostWithoutChangingValue()
    {
        var item = CreateItem(25m);
        var result = item.RecordCooperativeReceipt(2m, 500000m, _now, Guid.NewGuid(), 25m);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.OnHandQuantity, Is.EqualTo(50m));
            Assert.That(item.WeightedAverageCost, Is.EqualTo(20000m));
            Assert.That(item.Movements.Single().PackageQuantity, Is.EqualTo(2m));
            Assert.That(item.Movements.Single().Amount, Is.EqualTo(1000000m));
            Assert.That(item.Movements.Single().UnitPrice, Is.EqualTo(20000m));
        });
    }

    [Test]
    public void RecordReceipt_StockUnit_DoesNotApplyConfiguredPackageFactor()
    {
        var item = CreateItem(25m);
        var result = item.RecordCooperativeReceipt(2m, 10m, _now, Guid.NewGuid());
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.OnHandQuantity, Is.EqualTo(2m));
            Assert.That(item.WeightedAverageCost, Is.EqualTo(10m));
            Assert.That(item.Movements.Single().PackageQuantity, Is.Null);
        });
    }

    private static IEnumerable<decimal> InvalidFactors => [0m, -1m, 0.00001m, 100000000000000m];

    [TestCaseSource(nameof(InvalidFactors))]
    public void RecordReceipt_InvalidConversion_DoesNotMutateStock(decimal factor)
    {
        var item = CreateItem();
        var result = item.RecordCooperativeReceipt(1m, 1m, _now, Guid.NewGuid(), factor);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(item.OnHandQuantity, Is.Zero);
            Assert.That(item.Movements, Is.Empty);
        });
    }

    [Test]
    public void RecordReceipt_RepeatingUnitPrice_PreservesOriginalAmountAndWeightedCost()
    {
        var item = CreateItem();
        Assert.That(item.RecordCooperativeReceipt(1m, 1m, _now, Guid.NewGuid(), 3m).IsSuccess, Is.True);
        Assert.That(item.RecordCooperativeReceipt(3m, 2m, _now, Guid.NewGuid()).IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(item.OnHandQuantity, Is.EqualTo(6m));
            Assert.That(item.WeightedAverageCost, Is.EqualTo(1.1666m));
            Assert.That(item.Movements.First().Amount, Is.EqualTo(1m));
            Assert.That(item.Movements.First().UnitPrice, Is.EqualTo(0.3333m));
        });
    }
}
