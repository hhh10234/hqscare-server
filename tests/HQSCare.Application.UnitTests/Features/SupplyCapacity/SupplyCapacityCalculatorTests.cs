using HQSCare.Application.Features.SupplyCapacity;
using HQSCare.Application.Features.SupplyCapacity.Common;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.SupplyCapacity;

// UC-100, GBR-153 (AMENDMENT-v0.9 §6).
[TestFixture]
public sealed class SupplyCapacityCalculatorTests
{
    private static readonly Guid _a = Guid.NewGuid();
    private static readonly Guid _b = Guid.NewGuid();
    private static readonly Guid _commitment = Guid.NewGuid();

    // Orchard A expects 6 000 kg from 16/01 to 14/02/2027 (30 days: 16 in January, 14 in February).
    private static SupplyCapacityFacts Facts(decimal? outstanding = 1_000m) => new(new Dictionary<Guid, string> { [_a] = "Orchard A", [_b] = "Orchard B" },
        [new CapacitySeason(_a, 6_000m, new DateOnly(2027, 1, 16), new DateOnly(2027, 2, 14))],
        [new CapacityCommitment(_a, _commitment, new DateOnly(2027, 2, 10), outstanding), new CapacityCommitment(_b, Guid.NewGuid(), new DateOnly(2027, 2, 28), 500m)],
        [new CapacityDelivery(_a, new DateOnly(2027, 1, 31), 700m)]);

    [Test]
    public void ByMonth_SpreadsTheYieldByDayAndSubtractsPromisesAndDeliveries()
    {
        var response = SupplyCapacityCalculator.ByMonth(Facts(), new DateOnly(2027, 1, 20), new DateOnly(2027, 3, 1));
        Assert.Multiple(() =>
        {
            Assert.That(response.Months.Select(m => (m.Month.Month, m.ExpectedKg, m.CommittedKg, m.DeliveredKg, m.AvailableKg)),
                Is.EqualTo([(1, 3_200m, 0m, 700m, 2_500m), (2, 2_800m, 1_500m, 0m, 1_300m), (3, 0m, 0m, 0m, 0m)]));
            Assert.That(response.Months[1].Orchards.Select(o => (o.OrchardName, o.AvailableKg)), Is.EqualTo([("Orchard A", 1_800m), ("Orchard B", -500m)]));
            Assert.That(response.HasExpectedYield, Is.True);
            Assert.That(response.HasUnconvertible, Is.False);
        });
    }

    [Test]
    public void ByMonth_FlagsQuantitiesWithoutAKgFactor() =>
        Assert.That(SupplyCapacityCalculator.ByMonth(Facts(null), new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 1)).HasUnconvertible, Is.True);

    [Test]
    public void Remaining_LeavesTheEditedCommitmentOut()
    {
        Assert.Multiple(() =>
        {
            Assert.That(SupplyCapacityCalculator.RemainingKg(Facts(), null), Is.EqualTo(3_800m));
            Assert.That(SupplyCapacityCalculator.RemainingKg(Facts(), _commitment), Is.EqualTo(4_800m));
            Assert.That(SupplyCapacityCalculator.RemainingKg(Facts() with { Seasons = [] }, null), Is.Null);
        });
    }
}
