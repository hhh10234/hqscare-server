using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

// FE-02 AMENDMENT-v0.7 §A1–A3: the cooperative weighs a lot before inspection (GBR-136, GBR-137) and records how
// rejected quantity is handled (GBR-139).
[TestFixture]
public class DeliveryLotReceiptTests
{
    private static readonly DateTimeOffset _at = new(2026, 12, 20, 2, 0, 0, TimeSpan.Zero);
    private static readonly Guid _coop = Guid.NewGuid();
    private static readonly string[] _receiptFields = ["ReceivedQuantity", "WeighingNote"];
    private static readonly string[] _dispositionFields = ["DowngradedQuantity", "ReturnedQuantity", "DestroyedQuantity", "DestructionReason"];

    private static DeliveryLot ReceivedLot(decimal declared = 1000m, decimal received = 970m, string? note = "dap 30 kg")
    {
        var lot = DeliveryLotChangesTests.NewLot(declared);
        Assert.That(lot.Receive(received, note, _at, _coop).IsSuccess, Is.True);
        return lot;
    }

    // UC-029 Step 7: a negative part is refused even when the sum matches the weighed quantity.
    [TestCase(-10, 980)]
    [TestCase(980, -10)]
    public void Inspect_NegativePart_IsRefusedAndKeepsTheLot(int accepted, int rejected)
    {
        var lot = ReceivedLot();
        var result = lot.Inspect(accepted, rejected, "Checked", _at, _coop, rejectionReason: "Bruised", disposition: new RejectionDisposition(0m, Math.Max(rejected, 0), 0m, null));
        Assert.That(result.IsFailure, Is.True);
        Assert.That((lot.Status, lot.AcceptedQuantity, lot.InspectedAt), Is.EqualTo((DeliveryLotStatus.Received, (decimal?)null, (DateTimeOffset?)null)));
    }

    [Test]
    public void Receive_FromDelivered_SetsReceived()
    {
        var lot = ReceivedLot();
        Assert.Multiple(() =>
        {
            Assert.That(lot.Status, Is.EqualTo(DeliveryLotStatus.Received));
            Assert.That(lot.ReceivedQuantity, Is.EqualTo(970m));
            Assert.That(lot.WeighingNote, Is.EqualTo("dap 30 kg"));
            Assert.That(lot.ReceivedAt, Is.EqualTo(_at));
            Assert.That(lot.ReceivedBy, Is.EqualTo(_coop));
            Assert.That(lot.Shrinkage, Is.EqualTo(30m));
        });
    }

    [TestCase(940)]
    [TestCase(1060)]
    public void Receive_DifferenceAboveFivePercentWithoutNote_Fails(decimal received)
    {
        var lot = DeliveryLotChangesTests.NewLot(1000m);
        var result = lot.Receive(received, "  ", _at, _coop);
        Assert.That(result.Error.Code, Is.EqualTo("DeliveryLot.WeighingNoteRequired"));
        Assert.That(lot.Status, Is.EqualTo(DeliveryLotStatus.Delivered));
    }

    [TestCase(950)]
    [TestCase(1050)]
    [TestCase(1000)]
    public void Receive_DifferenceWithinFivePercent_NoNoteNeeded(decimal received)
    {
        var lot = DeliveryLotChangesTests.NewLot(1000m);
        Assert.That(lot.Receive(received, null, _at, _coop).IsSuccess, Is.True);
        Assert.That(lot.WeighingNote, Is.Null);
    }

    [Test]
    public void Receive_NotDelivered_Fails()
    {
        var lot = ReceivedLot();
        Assert.That(lot.Receive(970m, null, _at, _coop).Error.Code, Is.EqualTo("DeliveryLot.NotDelivered"));
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(1.00001)]
    public void Receive_InvalidQuantity_Fails(decimal received)
    {
        var lot = DeliveryLotChangesTests.NewLot(1m);
        Assert.That(lot.Receive(received, "note", _at, _coop).Error.Code, Is.EqualTo("DeliveryLot.ReceivedQuantityInvalid"));
    }

    [Test]
    public void UpdateAndCancel_AfterReceived_Fail()
    {
        var lot = ReceivedLot();
        Assert.Multiple(() =>
        {
            Assert.That(lot.Update(900m, lot.DeliveryDate, "Info", null).Error.Code, Is.EqualTo("DeliveryLot.NotEditable"));
            Assert.That(lot.Cancel("reason", _at).Error.Code, Is.EqualTo("DeliveryLot.NotEditable"));
        });
    }

    [Test]
    public void CorrectReceipt_UpdatesQuantityAndClearsResponse()
    {
        var lot = ReceivedLot();
        Assert.That(lot.RespondToReceipt(false, "Can lai", _at).IsSuccess, Is.True);
        var result = lot.CorrectReceipt(975m, "dap 25 kg", _at.AddHours(1), _coop);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EquivalentTo(_receiptFields));
            Assert.That(lot.ReceivedQuantity, Is.EqualTo(975m));
            Assert.That(lot.ReceiptDisputeReason, Is.Null);
            Assert.That(lot.ReceiptDisputedAt, Is.Null);
            Assert.That(lot.ReceiptAcknowledgedAt, Is.Null);
        });
    }

    [Test]
    public void CorrectReceipt_SameValues_FailsNoChanges()
    {
        var lot = ReceivedLot();
        Assert.That(lot.CorrectReceipt(970m, " dap 30 kg ", _at, _coop).Error.Code, Is.EqualTo("DeliveryLot.NoChanges"));
    }

    [Test]
    public void CorrectReceipt_NotReceived_Fails()
    {
        var lot = DeliveryLotChangesTests.NewLot(1000m);
        Assert.That(lot.CorrectReceipt(970m, "note", _at, _coop).Error.Code, Is.EqualTo("DeliveryLot.NotReceived"));
    }

    [Test]
    public void RespondToReceipt_Acknowledge_SetsTime()
    {
        var lot = ReceivedLot();
        Assert.That(lot.RespondToReceipt(true, null, _at).IsSuccess, Is.True);
        Assert.That(lot.ReceiptAcknowledgedAt, Is.EqualTo(_at));
    }

    [Test]
    public void RespondToReceipt_DisputeWithoutReason_Fails()
    {
        var lot = ReceivedLot();
        Assert.That(lot.RespondToReceipt(false, " ", _at).Error.Code, Is.EqualTo("DeliveryLot.ReceiptDisputeReasonRequired"));
    }

    [Test]
    public void RespondToReceipt_NotReceived_Fails()
    {
        var lot = DeliveryLotChangesTests.NewLot(1000m);
        Assert.That(lot.RespondToReceipt(true, null, _at).Error.Code, Is.EqualTo("DeliveryLot.NotReceived"));
    }

    [Test]
    public void Inspect_FromDelivered_Fails()
    {
        var lot = DeliveryLotChangesTests.NewLot(1000m);
        Assert.That(lot.Inspect(1000m, 0m, "Good", _at, _coop).Error.Code, Is.EqualTo("DeliveryLot.InvalidStatusForInspection"));
    }

    [Test]
    public void Inspect_MassBalanceUsesReceivedQuantity()
    {
        var ok = ReceivedLot();
        var wrong = ReceivedLot();
        Assert.Multiple(() =>
        {
            Assert.That(ok.Inspect(970m, 0m, "Good", _at, _coop).IsSuccess, Is.True);
            Assert.That(wrong.Inspect(1000m, 0m, "Good", _at, _coop).Error.Code, Is.EqualTo("DeliveryLot.MassConservationViolation"));
        });
    }

    [Test]
    public void Inspect_RejectedWithoutDisposition_Fails()
    {
        var lot = ReceivedLot();
        Assert.That(lot.Inspect(900m, 70m, "Bruised", _at, _coop, rejectionReason: "Bruised").Error.Code,
            Is.EqualTo("DeliveryLot.RejectionDispositionRequired"));
    }

    [Test]
    public void Inspect_DispositionSumMismatch_Fails()
    {
        var lot = ReceivedLot();
        var result = lot.Inspect(900m, 70m, "Bruised", _at, _coop, rejectionReason: "Bruised",
            disposition: new RejectionDisposition(40m, 20m, 0m, null), itemHasDowngradedPrice: true);
        Assert.That(result.Error.Code, Is.EqualTo("DeliveryLot.RejectionDispositionRequired"));
    }

    [Test]
    public void Inspect_DowngradedWithoutPrice_Fails()
    {
        var lot = ReceivedLot();
        var result = lot.Inspect(900m, 70m, "Bruised", _at, _coop, rejectionReason: "Bruised",
            disposition: new RejectionDisposition(40m, 30m, 0m, null), itemHasDowngradedPrice: false);
        Assert.That(result.Error.Code, Is.EqualTo("DeliveryLot.DowngradedPriceMissing"));
    }

    [Test]
    public void Inspect_DestroyedWithoutReason_Fails()
    {
        var lot = ReceivedLot();
        var result = lot.Inspect(900m, 70m, "Rotten", _at, _coop, rejectionReason: "Rotten",
            disposition: new RejectionDisposition(0m, 0m, 70m, "  "));
        Assert.That(result.Error.Code, Is.EqualTo("DeliveryLot.DestructionReasonRequired"));
    }

    [Test]
    public void Inspect_SplitDisposition_Succeeds()
    {
        var lot = ReceivedLot();
        var result = lot.Inspect(900m, 70m, "Bruised", _at, _coop, rejectionReason: "Bruised",
            disposition: new RejectionDisposition(40m, 30m, 0m, null), itemHasDowngradedPrice: true);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(lot.Status, Is.EqualTo(DeliveryLotStatus.Inspected));
            Assert.That(lot.DowngradedQuantity, Is.EqualTo(40m));
            Assert.That(lot.ReturnedQuantity, Is.EqualTo(30m));
            Assert.That(lot.DestroyedQuantity, Is.EqualTo(0m));
            Assert.That(lot.DestructionReason, Is.Null);
        });
    }

    [Test]
    public void Inspect_NoRejection_LeavesDispositionEmpty()
    {
        var lot = ReceivedLot();
        Assert.That(lot.Inspect(970m, 0m, "Good", _at, _coop).IsSuccess, Is.True);
        Assert.That(lot.DowngradedQuantity, Is.Null);
    }

    [Test]
    public void Inspect_NullGrade_UsesContractGrade()
    {
        var lot = ReceivedLot();
        Assert.That(lot.Inspect(970m, 0m, "Good", _at, _coop, contractGrade: "Loai 1").IsSuccess, Is.True);
        Assert.That(lot.Grade, Is.EqualTo("Loai 1"));
    }

    [Test]
    public void CorrectInspection_RequiresDispositionWhenRejectedChanges()
    {
        var lot = ReceivedLot();
        Assert.That(lot.Inspect(970m, 0m, "Good", _at, _coop).IsSuccess, Is.True);
        var result = lot.CorrectInspection(900m, 70m, "Bruised", _at, _coop, rejectionReason: "Bruised");
        Assert.That(result.Error.Code, Is.EqualTo("DeliveryLot.RejectionDispositionRequired"));
    }

    [Test]
    public void CorrectInspection_LegacyLotWithoutDisposition_AllowedWhenRejectedUnchanged()
    {
        var lot = ReceivedLot();
        Assert.That(lot.Inspect(900m, 70m, "Bruised", _at, _coop, rejectionReason: "Bruised",
            disposition: new RejectionDisposition(0m, 70m, 0m, null)).IsSuccess, Is.True);
        ClearDisposition(lot); // lots inspected before AMENDMENT-v0.7 have no disposition
        var result = lot.CorrectInspection(900m, 70m, "Bruised skin", _at, _coop, rejectionReason: "Bruised");
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(lot.ReturnedQuantity, Is.Null);
    }

    private static void ClearDisposition(DeliveryLot lot)
    {
        foreach (var name in _dispositionFields)
        {
            typeof(DeliveryLot).GetProperty(name)!.SetValue(lot, null);
        }
    }

    [Test]
    public void CountedQuantity_ByStatus()
    {
        Assert.Multiple(() =>
        {
            Assert.That(DeliveryLot.CountedQuantity(DeliveryLotStatus.Delivered, 1000m, null, null), Is.EqualTo(1000m));
            Assert.That(DeliveryLot.CountedQuantity(DeliveryLotStatus.Received, 1000m, 970m, null), Is.EqualTo(970m));
            Assert.That(DeliveryLot.CountedQuantity(DeliveryLotStatus.Inspected, 1000m, 970m, 900m), Is.EqualTo(900m));
            Assert.That(DeliveryLot.CountedQuantity(DeliveryLotStatus.Cancelled, 1000m, null, null), Is.EqualTo(0m));
        });
    }
}
