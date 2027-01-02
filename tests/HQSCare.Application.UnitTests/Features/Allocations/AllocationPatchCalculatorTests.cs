using NUnit.Framework;
using HQSCare.Application.Features.Allocations.Common;

namespace HQSCare.Application.UnitTests.Features.Allocations;

[TestFixture]
public class AllocationPatchCalculatorTests
{
    [Test]
    public void Calculate_PartialPatch_PreservesOmittedPairsAndAggregatesSameContractItem()
    {
        var item = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var orchard = Guid.NewGuid();
        var result = AllocationPatchCalculator.Calculate(
            [new AllocationPair(first, orchard, 40m), new AllocationPair(second, orchard, 30m)],
            [new AllocationPair(first, orchard, 70m)],
            [new AllocationPair(first, orchard, 80m), new AllocationPair(second, orchard, 30m)],
            [new AllocationSupplyItem(first, item), new AllocationSupplyItem(second, item)],
            [new AllocationItemTarget(item, 100m)]);
        Assert.Multiple(() =>
        {
            Assert.That(result.FinalPairs.Sum(p => p.Quantity), Is.EqualTo(100m));
            Assert.That(result.FinalPairs.Single(p => p.SupplyRequestItemId == second).Quantity, Is.EqualTo(30m));
            Assert.That(result.ChangedPairs, Has.Count.EqualTo(1));
            Assert.That(result.Warnings, Is.Empty);
        });
    }

    [Test]
    public void Calculate_BelowTargetAndAboveCommitment_ReturnsBothWarningsWithoutChangingQuantity()
    {
        var item = Guid.NewGuid();
        var supply = Guid.NewGuid();
        var orchard = Guid.NewGuid();
        var result = AllocationPatchCalculator.Calculate([], [new AllocationPair(supply, orchard, 60m)],
            [new AllocationPair(supply, orchard, 50m)], [new AllocationSupplyItem(supply, item)], [new AllocationItemTarget(item, 100m)]);
        Assert.That(result.Warnings.Select(w => w.Code), Is.EquivalentTo((string[])["ContractAllocation.BelowTarget", "ContractAllocation.AboveCommitment"]));
        Assert.That(result.FinalPairs.Single().Quantity, Is.EqualTo(60m));
    }

    // AMENDMENT-v0.10 §2: the buyer takes at most the required quantity plus the tolerance, so more than that warns.
    [TestCase(110, false)]
    [TestCase(110.0001, true)]
    public void Calculate_AboveTargetPlusTolerance_Warns(decimal quantity, bool warns)
    {
        var item = Guid.NewGuid();
        var supply = Guid.NewGuid();
        var pair = new AllocationPair(supply, Guid.NewGuid(), quantity);
        var result = AllocationPatchCalculator.Calculate([], [pair], [pair], [new AllocationSupplyItem(supply, item)], [new AllocationItemTarget(item, 100m, 10m)]);
        Assert.That(result.Warnings, Is.EqualTo(warns ? (AllocationWarning[])[new(AllocationPatchCalculator.AboveTarget, item, null, null)] : []));
    }

    // AMENDMENT-v0.6 §3: positive allocations to a commitment awaiting reconfirmation warn; zero allocations do not.
    [Test]
    public void Calculate_AwaitingReconfirmation_WarnsOnlyForPositivePairs()
    {
        var item = Guid.NewGuid();
        var supply = Guid.NewGuid();
        var waiting = Guid.NewGuid();
        var cleared = Guid.NewGuid();
        var zeroed = Guid.NewGuid();
        AllocationPair[] commitments = [new(supply, waiting, 40m), new(supply, cleared, 40m), new(supply, zeroed, 20m)];
        var result = AllocationPatchCalculator.Calculate([],
            [new AllocationPair(supply, waiting, 40m), new AllocationPair(supply, cleared, 40m), new AllocationPair(supply, zeroed, 0m)],
            commitments, [new AllocationSupplyItem(supply, item)], [new AllocationItemTarget(item, 80m)],
            [new AllocationPair(supply, waiting, 40m), new AllocationPair(supply, zeroed, 20m)]);
        Assert.That(result.Warnings,
            Is.EqualTo((AllocationWarning[])[new(AllocationPatchCalculator.TermsNotReconfirmed, item, supply, waiting)]));
    }

    [Test]
    public void Calculate_IdenticalPatch_IsNoOp()
    {
        var item = Guid.NewGuid();
        var supply = Guid.NewGuid();
        var orchard = Guid.NewGuid();
        var pair = new AllocationPair(supply, orchard, 0m);
        var result = AllocationPatchCalculator.Calculate([pair], [pair], [], [new AllocationSupplyItem(supply, item)], [new AllocationItemTarget(item, 10m)]);
        Assert.That(result.ChangedPairs, Is.Empty);
        Assert.That(result.FinalPairs.Single().Quantity, Is.Zero);
    }
}
