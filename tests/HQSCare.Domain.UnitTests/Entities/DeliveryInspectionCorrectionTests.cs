using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

// FE-02 AMENDMENT-v0.5 §4: the cooperative corrects an inspection result (GBR-126).
[TestFixture]
public class DeliveryInspectionCorrectionTests
{
    private static readonly DateTimeOffset _first = new(2026, 12, 6, 1, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset _later = new(2026, 12, 6, 5, 0, 0, TimeSpan.Zero);
    private static readonly string[] _quantityFields = ["AcceptedQuantity", "RejectedQuantity", "RejectionReason", "RejectionDisposition"];

    private static DeliveryLot InspectedLot()
    {
        var lot = DeliveryLotChangesTests.NewLot(10m);
        Assert.That(lot.Receive(10m, null, _first, Guid.NewGuid()).IsSuccess, Is.True);
        Assert.That(lot.Inspect(10m, 0m, "Good", _first, Guid.NewGuid(), "A").IsSuccess, Is.True);
        return lot;
    }

    [Test]
    public void Correct_Inspected_UpdatesResultAndReportsChangedFields()
    {
        var lot = InspectedLot();
        var corrector = Guid.NewGuid();
        var result = lot.CorrectInspection(7m, 3m, " Good ", _later, corrector, " A ", " Bruised ",
            new RejectionDisposition(0m, 3m, 0m, null));
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value, Is.EqualTo(_quantityFields));
            Assert.That(lot.AcceptedQuantity, Is.EqualTo(7m));
            Assert.That(lot.RejectedQuantity, Is.EqualTo(3m));
            Assert.That(lot.RejectionReason, Is.EqualTo("Bruised"));
            Assert.That(lot.ReturnedQuantity, Is.EqualTo(3m));
            Assert.That(lot.InspectedAt, Is.EqualTo(_later));
            Assert.That(lot.InspectedBy, Is.EqualTo(corrector));
            Assert.That(lot.Status, Is.EqualTo(DeliveryLotStatus.Inspected));
        });
    }

    [Test]
    public void Correct_SameResult_FailsNoChanges()
    {
        var lot = InspectedLot();
        Assert.That(lot.CorrectInspection(10m, 0m, "Good", _later, Guid.NewGuid(), "A").Error.Code, Is.EqualTo("DeliveryLot.NoChanges"));
        Assert.That(lot.InspectedAt, Is.EqualTo(_first));
    }

    [TestCase(6, 3, "Good", "Bruised", "DeliveryLot.MassConservationViolation")]
    [TestCase(7, 3, "Good", null, "DeliveryLot.RejectionReasonRequired")]
    [TestCase(7, 3, " ", "Bruised", "DeliveryLot.QualityResultRequired")]
    public void Correct_InvalidResult_FailsAndKeepsPrevious(decimal accepted, decimal rejected, string quality, string? reason, string code)
    {
        var lot = InspectedLot();
        var result = lot.CorrectInspection(accepted, rejected, quality, _later, Guid.NewGuid(), rejectionReason: reason);
        Assert.That(result.Error.Code, Is.EqualTo(code));
        Assert.That(lot.AcceptedQuantity, Is.EqualTo(10m));
    }

    [Test]
    public void Correct_PendingOrCancelled_FailsNotInspected()
    {
        var pending = DeliveryLotChangesTests.NewLot();
        var cancelled = DeliveryLotChangesTests.NewLot();
        cancelled.Cancel("Mistake", _first);
        Assert.Multiple(() =>
        {
            Assert.That(pending.CorrectInspection(10m, 0m, "Good", _later, Guid.NewGuid()).Error.Code, Is.EqualTo("DeliveryLot.NotInspected"));
            Assert.That(cancelled.CorrectInspection(10m, 0m, "Good", _later, Guid.NewGuid()).Error.Code, Is.EqualTo("DeliveryLot.NotInspected"));
        });
    }
}
