using HQSCare.Domain.Enums;
using HQSCare.Domain.Services;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Services;

// UC-100, GBR-153 (AMENDMENT-v0.14): an orchard estimates from its previous season, and the estimate is a range.
[TestFixture]
public sealed class YieldEstimateTests
{
    [TestCase(YieldOutlook.Less, 2400)]
    [TestCase(YieldOutlook.Same, 3200)]
    [TestCase(YieldOutlook.More, 4000)]
    public void Middle_MovesThePreviousSeasonByAQuarter(YieldOutlook outlook, decimal expected) =>
        Assert.That(YieldEstimate.MiddleKg(3_200m, outlook), Is.EqualTo(expected));

    [TestCase(3200, 2400, 4000)]
    [TestCase(3333.33, 2500, 4200)]
    [TestCase(450, 340, 560)]
    [TestCase(5, 4, 6)]
    public void Range_IsAQuarterEachWayInRoundNumbers(decimal middle, decimal low, decimal high) =>
        Assert.That(YieldEstimate.Range(middle), Is.EqualTo(new YieldRange(low, high)));
}
