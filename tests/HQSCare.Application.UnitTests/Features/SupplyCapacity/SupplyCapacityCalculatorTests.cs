using HQSCare.Application.Features.SupplyCapacity;
using HQSCare.Application.Features.SupplyCapacity.Common;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.SupplyCapacity;

// UC-100, GBR-153, GBR-159 (AMENDMENT-v0.14): what the cooperative can still promise, as a range.
[TestFixture]
public sealed class SupplyCapacityCalculatorTests
{
    private static readonly Guid _a = Guid.NewGuid();
    private static readonly Guid _b = Guid.NewGuid();
    private static readonly Guid _commitment = Guid.NewGuid();
    private static readonly DateOnly _today = new(2027, 1, 16);

    // Orchard A expects 6 000 kg (4 500 to 7 500) from 01/01 to 14/02/2027 and has picked 1 500 kg: 3 000 to 6 000 kg are left for 30 days,
    // 16 of them in January.
    private static SupplyOutlookFacts Facts(params CapacityPromise[] promises) => new(
        [new CapacityEstimate(_a, "Orchard A", 6_000m, 1_500m, new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 14))],
        promises, [new CapacityQuota(_a, 400m)], [new OrchardWithoutEstimate(_b, "Orchard B")]);

    [Test]
    public void Outlook_SpreadsWhatIsLeftToPickOverTheRemainingDays()
    {
        var months = SupplyCapacityCalculator.Outlook(Facts(), _today, null).Months;
        Assert.That(months.Select(m => (m.Month, m.SupplyLowKg, m.SupplyHighKg)), Is.EqualTo([
            (new DateOnly(2027, 1, 1), 1_600m, 3_200m), (new DateOnly(2027, 2, 1), 3_000m, 6_000m)]));
    }

    [Test]
    public void Outlook_TakesWhatIsPromisedToBuyersOffAndKeepsEnoughForLaterContracts()
    {
        var response = SupplyCapacityCalculator.Outlook(
            Facts(new CapacityPromise(new DateOnly(2027, 1, 20), 500m), new CapacityPromise(new DateOnly(2027, 2, 28), 2_000m)), _today, null);
        Assert.That(response.Months.Select(m => (m.PromisedKg, m.AvailableLowKg, m.AvailableHighKg)), Is.EqualTo([
            // January leaves 1 100 by itself, but 500 of it is needed in February in a poor season.
            (500m, 500m, 2_700m), (2_500m, 500m, 3_500m)]));
    }

    [Test]
    public void Outlook_CountsAnOverdueContractAsOwedToday()
    {
        var response = SupplyCapacityCalculator.Outlook(Facts(new CapacityPromise(new DateOnly(2026, 12, 20), 700m)), _today, null);
        Assert.Multiple(() =>
        {
            Assert.That(response.OverdueKg, Is.EqualTo(700m));
            Assert.That(response.Months[0].PromisedKg, Is.EqualTo(700m));
        });
    }

    [Test]
    public void Outlook_AnswersForADeadlineInsideAMonth()
    {
        // Ten of the thirty days are over by 25/01.
        var response = SupplyCapacityCalculator.Outlook(Facts(), _today, new DateOnly(2027, 1, 25));
        Assert.That((response.ByDeadline!.AvailableLowKg, response.ByDeadline.AvailableHighKg), Is.EqualTo((1_000m, 2_000m)));
    }

    [Test]
    public void Outlook_ListsTheOrchardsWithMostLeftFirst()
    {
        var facts = Facts() with
        {
            Estimates = [.. Facts().Estimates, new CapacityEstimate(_b, "Orchard B", 20_000m, 0m, new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 28))],
            WithoutEstimate = []
        };
        var orchards = SupplyCapacityCalculator.Outlook(facts, _today, null).Orchards;
        Assert.That(orchards.Select(o => (o.OrchardName, o.SupplyLowKg, o.SupplyHighKg, o.AcceptedKg, o.FreeLowKg, o.FreeHighKg)), Is.EqualTo([
            ("Orchard B", 15_000m, 25_000m, 0m, 15_000m, 25_000m), ("Orchard A", 3_000m, 6_000m, 400m, 2_600m, 5_600m)]));
    }

    [Test]
    public void Outlook_NothingLeft_WhenTheHarvestPeriodIsOverOrMoreWasPickedThanExpected()
    {
        Assert.That(SupplyCapacityCalculator.Outlook(Facts(), new DateOnly(2027, 2, 15), null).Orchards.Single().SupplyHighKg, Is.Zero);
        var picked = Facts() with { Estimates = [new CapacityEstimate(_a, "Orchard A", 6_000m, 5_000m, new DateOnly(2027, 1, 1), new DateOnly(2027, 2, 14))] };
        Assert.That(SupplyCapacityCalculator.Outlook(picked, _today, null).Orchards.Select(o => (o.SupplyLowKg, o.SupplyHighKg)), Is.EqualTo([(0m, 2_500m)]));
    }

    [Test]
    public void Outlook_ReportsMissingEstimatesAndQuantitiesWithoutAKgFactor()
    {
        var response = SupplyCapacityCalculator.Outlook(Facts(new CapacityPromise(_today, null)), _today, null);
        Assert.Multiple(() =>
        {
            Assert.That(response.OrchardsWithoutEstimate.Select(o => o.OrchardName), Is.EqualTo(["Orchard B"]));
            Assert.That(response.HasUnconvertible, Is.True);
            Assert.That(SupplyCapacityCalculator.Outlook(Facts() with { Estimates = [] }, _today, null).Months, Is.Empty);
        });
    }

    // An orchard with one zone estimated and another not is counted, so it is not named as missing.
    [Test]
    public void Outlook_NamesOnlyOrchardsWithoutAnyEstimate()
    {
        var facts = Facts() with { WithoutEstimate = [new OrchardWithoutEstimate(_a, "Orchard A"), new OrchardWithoutEstimate(_b, "Orchard B")] };
        Assert.That(SupplyCapacityCalculator.Outlook(facts, _today, null).OrchardsWithoutEstimate.Select(o => o.OrchardName), Is.EqualTo(["Orchard B"]));
    }

    // 100 units are required in tranches of 60 and 40 and 75 are shipped or in stock: only 25 of the second tranche are still owed.
    [Test]
    public void Promises_StockCoversTheFirstTranches()
    {
        var (first, second) = (new DateOnly(2027, 1, 20), new DateOnly(2027, 2, 20));
        Assert.Multiple(() =>
        {
            Assert.That(SupplyCapacityCalculator.Promises(100m, 75m, second, [(first, 60m), (second, 40m)], 100m), Is.EqualTo([new CapacityPromise(second, 2_500m)]));
            Assert.That(SupplyCapacityCalculator.Promises(100m, 30m, second, [], 1m), Is.EqualTo([new CapacityPromise(second, 70m)]));
            Assert.That(SupplyCapacityCalculator.Promises(100m, 120m, second, [], 1m), Is.Empty);
            Assert.That(SupplyCapacityCalculator.Promises(100m, 0m, second, [], null), Is.EqualTo([new CapacityPromise(second, null)]));
        });
    }

    // MSG-132 keeps comparing with the middle of the estimate.
    [Test]
    public void Remaining_LeavesTheEditedCommitmentOut()
    {
        var facts = new SupplyCapacityFacts([new CapacitySeason(_a, 6_000m)],
            [new CapacityCommitment(_commitment, 1_000m), new CapacityCommitment(Guid.NewGuid(), 500m)], [new CapacityDelivery(700m)]);
        Assert.Multiple(() =>
        {
            Assert.That(SupplyCapacityCalculator.RemainingKg(facts, null), Is.EqualTo(3_800m));
            Assert.That(SupplyCapacityCalculator.RemainingKg(facts, _commitment), Is.EqualTo(4_800m));
            Assert.That(SupplyCapacityCalculator.RemainingKg(facts with { Seasons = [] }, null), Is.Null);
        });
    }
}
