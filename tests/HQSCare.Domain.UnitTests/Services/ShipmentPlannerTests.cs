using HQSCare.Domain.Services;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Services;

// GBR-145 (AMENDMENT-v0.9 §2, D4).
[TestFixture]
public sealed class ShipmentPlannerTests
{
    private static readonly Guid _a = new("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid _b = new("00000000-0000-0000-0000-00000000000b");
    private static readonly DateOnly _day = new(2026, 12, 1);

    private static ShippableLot Lot(string code, Guid orchard, int day, decimal unshipped) => new(Guid.NewGuid(), code, orchard, _day.AddDays(day), unshipped);

    private static Dictionary<string, decimal> Plan(decimal remaining, ShippableLot[] lots, params (Guid Orchard, decimal Within, decimal Allocated)[] quotas)
    {
        var proposed = ShipmentPlanner.Propose(remaining, lots, quotas.ToDictionary(q => q.Orchard, q => new OrchardShipmentQuota(q.Within, q.Allocated)));
        return lots.ToDictionary(l => l.LotCode, l => proposed[l.LotId]);
    }

    [Test]
    public void WithinAllocation_OldestDeliveryFirst()
    {
        var plan = Plan(50m, [Lot("L2", _a, 2, 30m), Lot("L1", _b, 1, 40m)], (_a, 30m, 30m), (_b, 40m, 40m));
        Assert.That(plan, Is.EqualTo(new Dictionary<string, decimal> { ["L1"] = 40m, ["L2"] = 10m }));
    }

    [Test]
    public void AboveAllocation_IsUsedOnlyAfterEveryAllocatedLot()
    {
        var plan = Plan(60m, [Lot("L1", _a, 1, 50m), Lot("L2", _b, 2, 30m)], (_a, 20m, 20m), (_b, 30m, 30m));
        Assert.That(plan, Is.EqualTo(new Dictionary<string, decimal> { ["L1"] = 30m, ["L2"] = 30m }));
    }

    [Test]
    public void AboveAllocation_IsSharedByAllocation()
    {
        var plan = Plan(140m, [Lot("L1", _a, 1, 100m), Lot("L2", _b, 1, 100m)], (_a, 30m, 30m), (_b, 70m, 70m));
        Assert.That(plan, Is.EqualTo(new Dictionary<string, decimal> { ["L1"] = 42m, ["L2"] = 98m }));
    }

    [Test]
    public void AboveAllocation_ShortOrchardLeavesItsPartToTheOther()
    {
        var plan = Plan(150m, [Lot("L1", _a, 1, 100m), Lot("L2", _b, 1, 75m)], (_a, 30m, 30m), (_b, 70m, 70m));
        Assert.That(plan, Is.EqualTo(new Dictionary<string, decimal> { ["L1"] = 75m, ["L2"] = 75m }));
    }

    [TestCase(0)]
    [TestCase(-5)]
    public void NothingRemaining_ProposesZero(decimal remaining) =>
        Assert.That(Plan(remaining, [Lot("L1", _a, 1, 100m)], (_a, 30m, 30m))["L1"], Is.Zero);

    // Never proposes more than remaining or than a lot holds, and uses everything it can, whatever the rounding.
    [TestCase(100, 33.3333, 33.3333, 33.3333)]
    [TestCase(10, 0, 0, 0)]
    [TestCase(7.0001, 1, 1, 1)]
    public void Totals_AreExact(decimal remaining, decimal qa, decimal qb, decimal qc)
    {
        var c = new Guid("00000000-0000-0000-0000-00000000000c");
        ShippableLot[] lots = [Lot("L1", _a, 1, 50m), Lot("L2", _b, 1, 50m), Lot("L3", c, 1, 50m)];
        var proposed = ShipmentPlanner.Propose(remaining, lots, new Dictionary<Guid, OrchardShipmentQuota>
        {
            [_a] = new(qa, qa), [_b] = new(qb, qb), [c] = new(qc, qc)
        });
        Assert.Multiple(() =>
        {
            Assert.That(proposed.Values.Sum(), Is.EqualTo(remaining));
            Assert.That(lots.All(l => proposed[l.LotId] >= 0m && proposed[l.LotId] <= l.Unshipped && decimal.Round(proposed[l.LotId], 4) == proposed[l.LotId]), Is.True);
        });
    }
}
