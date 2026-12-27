using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

// FE-02 AMENDMENT-v0.8 B1-B4: registration closes, orchards answer allocations and supplementary requests (F4), and ask for a
// decrease of an accepted commitment (F6).
[TestFixture]
public class AllocationResponseTests
{
    private static readonly DateOnly _today = new(2026, 12, 20);
    private static readonly DateTimeOffset _now = new(2026, 12, 20, 3, 0, 0, TimeSpan.Zero);

    private static ContractAllocation Proposed(decimal quantity = 100m) =>
        ContractAllocation.Propose(Guid.NewGuid(), Guid.NewGuid(), quantity, _today).Value;

    [Test]
    public void Propose_WaitsTwoDaysForTheAnswer_AndAcceptTakesTheWholeOffer()
    {
        var allocation = Proposed();
        Assert.That(allocation.ResponseStatus, Is.EqualTo(OfferResponseStatus.Pending));
        Assert.That(allocation.AcceptedQuantity, Is.Zero);
        Assert.That(allocation.ResponseDeadline, Is.EqualTo(_today.AddDays(2)));
        Assert.That(allocation.Accept(_today.AddDays(2), _now).IsSuccess, Is.True);
        Assert.That(allocation.AcceptedQuantity, Is.EqualTo(100m));
        Assert.That(allocation.Accept(_today, _now).Error, Is.EqualTo(OfferResponseErrors.NotPending));
    }

    [Test]
    public void Answer_AfterTheDeadline_IsRefusedAndStaysPending()
    {
        var allocation = Proposed();
        Assert.That(allocation.Accept(_today.AddDays(3), _now).Error, Is.EqualTo(OfferResponseErrors.ResponsePeriodEnded));
        Assert.That(allocation.ResponseStatus, Is.EqualTo(OfferResponseStatus.Pending));
    }

    [Test]
    public void Increase_KeepsTheAcceptedPart_AndADeclineReturnsToIt()
    {
        var allocation = Proposed();
        allocation.Accept(_today, _now);
        Assert.That(allocation.Offer(150m, _today.AddDays(1)).IsSuccess, Is.True);
        Assert.That(allocation.ResponseStatus, Is.EqualTo(OfferResponseStatus.Pending));
        Assert.That(allocation.AcceptedQuantity, Is.EqualTo(100m));
        Assert.That(allocation.Decline("  ", _today.AddDays(1), _now).Error, Is.EqualTo(OfferResponseErrors.DeclineReasonRequired));
        Assert.That(allocation.Decline("Thiếu người hái", _today.AddDays(1), _now).IsSuccess, Is.True);
        Assert.That(allocation.AllocatedQuantity, Is.EqualTo(100m));
        Assert.That(allocation.ResponseStatus, Is.EqualTo(OfferResponseStatus.Declined));
    }

    [Test]
    public void Decrease_AppliesAtOnceToBothQuantities()
    {
        var allocation = Proposed();
        allocation.Accept(_today, _now);
        allocation.Offer(60m, _today);
        Assert.That(allocation.AllocatedQuantity, Is.EqualTo(60m));
        Assert.That(allocation.AcceptedQuantity, Is.EqualTo(60m));
        Assert.That(allocation.ResponseStatus, Is.EqualTo(OfferResponseStatus.Accepted));
    }

    // GBR-141: an answer that never came does not block the plan; offering the quantity again starts a new two-day period.
    [TestCase(100)]
    [TestCase(80)]
    public void Offer_AfterTheDeadlinePassedUnanswered_AsksTheOrchardAgain(int quantity)
    {
        var allocation = Proposed();
        allocation.MarkReminded();
        allocation.Offer(quantity, _today.AddDays(3));
        Assert.Multiple(() =>
        {
            Assert.That(allocation.ResponseStatus, Is.EqualTo(OfferResponseStatus.Pending));
            Assert.That(allocation.ResponseDeadline, Is.EqualTo(_today.AddDays(5)));
            Assert.That(allocation.ReminderCount, Is.Zero);
            Assert.That(allocation.Accept(_today.AddDays(5), _now).IsSuccess, Is.True);
            Assert.That(allocation.AcceptedQuantity, Is.EqualTo((decimal)quantity));
        });
    }

    [Test]
    public void Offer_SameQuantityWhileTheOrchardMayStillAnswer_KeepsItsDeadline()
    {
        var allocation = Proposed();
        allocation.Offer(100m, _today.AddDays(1));
        Assert.That(allocation.ResponseDeadline, Is.EqualTo(_today.AddDays(2)));
    }

    [Test]
    public void DeclinedNewAllocation_GoesBackToZero()
    {
        var allocation = Proposed();
        allocation.Decline("Không đủ sản lượng", _today, _now);
        Assert.That(allocation.AllocatedQuantity, Is.Zero);
    }

    [Test]
    public void LegacyCreate_IsAlreadyAccepted()
    {
        var allocation = ContractAllocation.Create(Guid.NewGuid(), Guid.NewGuid(), 80m, _today).Value;
        Assert.That(allocation.ResponseStatus, Is.EqualTo(OfferResponseStatus.Accepted));
        Assert.That(allocation.AcceptedQuantity, Is.EqualTo(80m));
    }

    [Test]
    public void SupplementaryRequest_AwaitingAnswer_HoldsQuantityOnlyUntilTheDeadline()
    {
        var request = SupplementaryRequest.Create(Guid.NewGuid(), Guid.NewGuid(), 50m, _today, _today.AddDays(10), 0m, 100m, "Giao thêm").Value;
        Assert.That(request.ResponseStatus, Is.EqualTo(OfferResponseStatus.Accepted));
        request.AwaitResponse(_today);
        Assert.That(request.HoldsQuantity(_today.AddDays(2)), Is.True);
        Assert.That(request.HoldsQuantity(_today.AddDays(3)), Is.False);
        Assert.That(request.Decline("Hết hàng", _today, _now).IsSuccess, Is.True);
        Assert.That(request.HoldsQuantity(_today), Is.False);
    }

    [Test]
    public void Adjustment_IsDecreaseOnly_NotBelowDelivered_AndRejectionNeedsANote()
    {
        var commitment = Guid.NewGuid();
        Assert.That(CommitmentAdjustmentRequest.Create(commitment, 100m, 100m, 0m, "x").Error, Is.EqualTo(CommitmentAdjustmentErrors.InvalidQuantity));
        Assert.That(CommitmentAdjustmentRequest.Create(commitment, 100m, 30m, 40m, "x").Error, Is.EqualTo(CommitmentAdjustmentErrors.BelowDelivered));
        Assert.That(CommitmentAdjustmentRequest.Create(commitment, 100m, 60m, 0m, " ").Error, Is.EqualTo(CommitmentAdjustmentErrors.TextRequired));
        var request = CommitmentAdjustmentRequest.Create(commitment, 100m, 60m, 0m, "Sâu bệnh").Value;
        Assert.That(request.Reject(Guid.NewGuid(), _now, null).Error, Is.EqualTo(CommitmentAdjustmentErrors.TextRequired));
        Assert.That(request.Approve(Guid.NewGuid(), _now, 70m, null).Error, Is.EqualTo(CommitmentAdjustmentErrors.BelowDelivered));
        Assert.That(request.Approve(Guid.NewGuid(), _now, 10m, null).IsSuccess, Is.True);
        Assert.That(request.Status, Is.EqualTo(CommitmentAdjustmentStatus.Approved));
        Assert.That(request.Reject(Guid.NewGuid(), _now, "x").Error, Is.EqualTo(CommitmentAdjustmentErrors.NotPending));
    }
}
