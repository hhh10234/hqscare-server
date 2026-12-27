using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Services;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Services;

// GBR-146, GBR-149, GBR-150 (AMENDMENT-v0.9 §5).
[TestFixture]
public sealed class SettlementCalculatorTests
{
    private static readonly Guid _item = Guid.NewGuid();
    private static readonly DateOnly _day = new(2026, 12, 1);

    private static SettlementLot Lot(string code, int day, decimal accepted, decimal shipped, decimal returned = 0m, decimal substandard = 0m,
        decimal? price = 20_000m, decimal fee = 0m, decimal unsettled = 0m) =>
        new(Guid.NewGuid(), code, _day.AddDays(day), _item, "Mango", accepted, substandard, shipped, returned, unsettled, price, 5_000m, fee);

    private static SettlementSource Calculate(decimal quota, params SettlementLot[] lots) =>
        SettlementCalculator.CalculateOriginal(lots, new Dictionary<Guid, decimal> { [_item] = quota }, []).Value;

    private static (SettlementLineKind, decimal, decimal)[] Lines(SettlementSource source) => source.Lines.Select(l => (l.Kind, l.Quantity, l.Amount)).ToArray();

    [Test]
    public void SoldQuantity_IsShippedMinusReturned() =>
        Assert.That(Lines(Calculate(100m, Lot("A", 1, 100m, 100m, returned: 10m))), Is.EqualTo([(SettlementLineKind.Sale, 90m, 1_800_000m)]));

    // Allocated 80, accepted 100, shipped 50: 30 more are within the allocation and paid, 20 go back to the orchard.
    [Test]
    public void UnshippedQuantity_IsPaidOnlyWithinTheAllocation() =>
        Assert.That(Lines(Calculate(80m, Lot("A", 1, 100m, 50m))), Is.EqualTo([(SettlementLineKind.Sale, 50m, 1_000_000m),
            (SettlementLineKind.Unshipped, 30m, 600_000m), (SettlementLineKind.SurplusReturned, 20m, 0m)]));

    [Test]
    public void UnshippedWithinAllocation_FillsOldestLotFirst() =>
        Assert.That(Lines(Calculate(30m, Lot("B", 2, 20m, 0m), Lot("A", 1, 20m, 0m))), Is.EqualTo([(SettlementLineKind.Unshipped, 20m, 400_000m),
            (SettlementLineKind.Unshipped, 10m, 200_000m), (SettlementLineKind.SurplusReturned, 10m, 0m)]));

    // Goods the buyer returned were shipped, so they are neither sold nor paid as unshipped produce.
    [Test]
    public void ReturnedGoods_AreNotPaidAsUnshipped() =>
        Assert.That(Lines(Calculate(50m, Lot("A", 1, 50m, 50m, returned: 50m))), Is.Empty);

    [Test]
    public void Substandard_UsesItsOwnPrice() =>
        Assert.That(Lines(Calculate(100m, Lot("A", 1, 10m, 10m, substandard: 4m))), Is.EqualTo([(SettlementLineKind.Sale, 10m, 200_000m),
            (SettlementLineKind.Substandard, 4m, 20_000m)]));

    [Test]
    public void ServiceFee_IsChargedOnSoldQuantityPerRate()
    {
        var fees = Calculate(100m, Lot("A", 1, 60m, 50m, returned: 10m, fee: 500m), Lot("B", 2, 10m, 10m, fee: 500m), Lot("C", 3, 10m, 0m, fee: 500m)).ServiceFees;
        Assert.That(fees, Is.EqualTo([new ServiceFeeInput("Mango", 50m, 500m)]));
    }

    [Test]
    public void MissingPrice_IsReportedOnlyWhenItMatters()
    {
        Assert.That(SettlementCalculator.CalculateOriginal([Lot("A", 1, 10m, 10m, price: null)], new Dictionary<Guid, decimal>(), []).Error,
            Is.EqualTo(SettlementStatementErrors.PriceMissing));
        Assert.That(SettlementCalculator.CalculateOriginal([Lot("A", 1, 10m, 0m, price: null)], new Dictionary<Guid, decimal>(), []).IsSuccess, Is.True);
    }

    [Test]
    public void Adjustment_TakesBackOnlyUnsettledReturnsWithTheirFee()
    {
        var source = SettlementCalculator.CalculateAdjustment([Lot("A", 1, 100m, 100m, returned: 15m, fee: 500m, unsettled: 5m), Lot("B", 2, 10m, 10m)]).Value;
        Assert.Multiple(() =>
        {
            Assert.That(Lines(source), Is.EqualTo([(SettlementLineKind.Sale, -5m, -100_000m)]));
            Assert.That(source.ServiceFees, Is.EqualTo([new ServiceFeeInput("Mango", -5m, 500m)]));
        });
    }
}
