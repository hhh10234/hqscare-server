using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

// UC-101, GBR-155 (AMENDMENT-v0.9 §7).
[TestFixture]
public sealed class ContractDeliveryScheduleTests
{
    private static readonly DateOnly _deadline = new(2027, 1, 31);

    private static readonly DateOnly _today = _deadline.AddDays(-30);

    private static ContractItem Item() =>
        ContractItem.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Grade A", 100m, 10m, _deadline).Value;

    private static DeliveryTrancheInput T(decimal quantity, int daysBefore) => new(quantity, _deadline.AddDays(-daysBefore));

    [Test]
    public void Replace_Valid_KeepsOrderAndCanBeCleared()
    {
        var item = Item();
        Assert.That(item.ReplaceSchedule([T(40m, 20), T(60m, 0)], _today).IsSuccess, Is.True);
        Assert.That(item.DeliveryTranches.OrderBy(t => t.Sequence).Select(t => (t.Sequence, t.Quantity)), Is.EqualTo([(1, 40m), (2, 60m)]));
        Assert.That(item.ReplaceSchedule([T(30m, 20), T(30m, 10), T(40m, 0)], _today).IsSuccess, Is.True);
        Assert.That(item.DeliveryTranches, Has.Count.EqualTo(3));
        Assert.That(item.ReplaceSchedule([], _today).IsSuccess, Is.True);
        Assert.That(item.DeliveryTranches, Is.Empty);
    }

    [TestCase("sum", ContractItemErrors.ScheduleQuantityMismatchCode)]
    [TestCase("order", ContractItemErrors.ScheduleDeadlineInvalidCode)]
    [TestCase("late", ContractItemErrors.ScheduleDeadlineInvalidCode)]
    public void Replace_Invalid_KeepsThePreviousSchedule(string variant, string code)
    {
        var item = Item();
        Assert.That(item.ReplaceSchedule([T(40m, 20), T(60m, 0)], _today).IsSuccess, Is.True);
        DeliveryTrancheInput[] next = variant switch
        {
            "sum" => [T(40m, 20), T(59m, 0)],
            "order" => [T(40m, 10), T(60m, 10)],
            _ => [T(40m, 20), T(60m, -1)]
        };
        Assert.That(item.ReplaceSchedule(next, _today).Error.Code, Is.EqualTo(code));
        Assert.That(item.DeliveryTranches.OrderBy(t => t.Sequence).Select(t => t.Quantity), Is.EqualTo([40m, 60m]));
    }

    [Test]
    public void Replace_ShippedTranche_IsLockedAndLaterOnesAreNot()
    {
        var item = Item();
        Assert.That(item.ReplaceSchedule([T(40m, 20), T(60m, 0)], _today).IsSuccess, Is.True);
        item.RecordShipment(50m);
        Assert.Multiple(() =>
        {
            Assert.That(item.ReplaceSchedule([T(50m, 20), T(50m, 0)], _today).Error, Is.EqualTo(ContractItemErrors.TrancheLocked));
            Assert.That(item.ReplaceSchedule([], _today).Error, Is.EqualTo(ContractItemErrors.TrancheLocked));
            Assert.That(item.ReplaceSchedule([T(40m, 20), T(20m, 5), T(40m, 0)], _today).IsSuccess, Is.True);
        });
        item.RecordReturn(20m);
        Assert.That(item.ReplaceSchedule([T(100m, 0)], _today).IsSuccess, Is.True, "A return below the tranche quantity unlocks it again.");
    }

    // AMENDMENT-v0.10 §5: a tranche that became late stays, but a new or moved one cannot start in the past.
    [Test]
    public void Replace_PastDeadline_OnlyAnUnchangedTrancheMayBeLate()
    {
        var item = Item();
        Assert.That(item.ReplaceSchedule([T(40m, 31), T(60m, 0)], _today).Error, Is.EqualTo(ContractItemErrors.ScheduleDeadlineInPast));
        Assert.That(item.ReplaceSchedule([T(40m, 20), T(60m, 0)], _today).IsSuccess, Is.True);
        var later = _deadline.AddDays(-10);
        Assert.That(item.ReplaceSchedule([T(40m, 20), T(30m, 5), T(30m, 0)], later).IsSuccess, Is.True);
        Assert.That(item.ReplaceSchedule([T(40m, 19), T(60m, 0)], later).Error, Is.EqualTo(ContractItemErrors.ScheduleDeadlineInPast));
    }

    // D14: an amendment that no longer fits the schedule drops it; an unrelated amendment keeps it.
    [TestCase(120, 0, 0)]
    [TestCase(100, -1, 0)]
    [TestCase(100, 1, 2)]
    public void Amend_DropsAScheduleThatNoLongerFits(decimal required, int deadlineShift, int expectedTranches)
    {
        var contract = OutputContract.Create("SCHEDULE", "Buyer", _deadline.AddMonths(-2), _deadline.AddMonths(1)).Value;
        var item = contract.AddItem(Guid.NewGuid(), Guid.NewGuid(), "Grade A", 100m, 10m, _deadline).Value;
        Assert.That(item.ReplaceSchedule([T(40m, 20), T(60m, 0)], _today).IsSuccess, Is.True);
        var amended = contract.Amend("Buyer", contract.SigningDate, contract.ExpiryDate, null, [new ContractItemAmendment(item.Id, item.FruitTypeId, null,
            item.UnitId, "Grade A", null, required, 11m, _deadline.AddDays(deadlineShift))], [], new Dictionary<Guid, ContractItemUsage>(), false);
        Assert.That(amended.IsSuccess, Is.True);
        Assert.That(item.DeliveryTranches, Has.Count.EqualTo(expectedTranches));
    }
}
