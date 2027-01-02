using HQSCare.Domain.Entities;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

// FE-02 AMENDMENT-v0.6 §2: accepted terms version, reconfirmation (UC-090) and withdrawal while awaiting it (GBR-132).
[TestFixture]
public class OutputCommitmentReconfirmationTests
{
    private static readonly DateOnly _deadline = new(2026, 12, 10);
    private static readonly DateOnly _beforeDeadline = new(2026, 12, 8);
    private static readonly DateOnly _afterDeadline = new(2026, 12, 12);
    private static readonly DateTimeOffset _now = new(2026, 12, 8, 3, 0, 0, TimeSpan.Zero);
    private static readonly CommitmentTerms _v1 = new(1, "Grade A", 12_000m);
    private static readonly CommitmentTerms _v3 = new(3, "Grade C", 10_000m);

    private static OutputCommitment Committed(decimal quantity = 100m) =>
        OutputCommitment.Create(Guid.NewGuid(), Guid.NewGuid(), quantity, _beforeDeadline, _now, _deadline, terms: _v1).Value;

    [Test]
    public void Create_WithTerms_RecordsAcceptedSnapshot()
    {
        var commitment = Committed();
        Assert.Multiple(() =>
        {
            Assert.That(commitment.AcceptedTermsVersion, Is.EqualTo(1));
            Assert.That(commitment.AcceptedQualityCriteria, Is.EqualTo("Grade A"));
            Assert.That(commitment.AcceptedMemberPurchasePrice, Is.EqualTo(12_000m));
            Assert.That(commitment.NeedsReconfirmation(1), Is.False);
            Assert.That(commitment.NeedsReconfirmation(2), Is.True);
        });
    }

    [Test]
    public void Create_WithoutTerms_DefaultsToVersionOne()
    {
        var commitment = OutputCommitment.Create(Guid.NewGuid(), Guid.NewGuid(), 5m, _beforeDeadline, _now, _deadline).Value;
        Assert.That(commitment.AcceptedTermsVersion, Is.EqualTo(1));
        Assert.That(commitment.AcceptedQualityCriteria, Is.Null);
    }

    [Test]
    public void Reconfirm_AfterTwoBumps_SetsCurrentVersionAndSnapshot()
    {
        var commitment = Committed();
        var result = commitment.Reconfirm(3, _v3, null, _afterDeadline, _now, _deadline, requestClosed: false, hasActiveLots: true);
        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(commitment.AcceptedTermsVersion, Is.EqualTo(3));
            Assert.That(commitment.AcceptedQualityCriteria, Is.EqualTo("Grade C"));
            Assert.That(commitment.AcceptedMemberPurchasePrice, Is.EqualTo(10_000m));
            Assert.That(commitment.CommittedQuantity, Is.EqualTo(100m));
            Assert.That(commitment.NeedsReconfirmation(3), Is.False);
        });
    }

    // GBR-131: a higher price or a lower fee needs no reconfirmation, so it reaches a commitment that is up to date by itself.
    [Test]
    public void TakeBetterTerms_WhenUpToDate_AppliesPriceAndFee()
    {
        var commitment = Committed();
        commitment.TakeBetterTerms(new CommitmentTerms(1, "Grade A", 15_000m, 100m));
        Assert.Multiple(() =>
        {
            Assert.That(commitment.AcceptedMemberPurchasePrice, Is.EqualTo(15_000m));
            Assert.That(commitment.AcceptedServiceFeePerUnit, Is.EqualTo(100m));
            Assert.That(commitment.AcceptedTermsVersion, Is.EqualTo(1));
        });
    }

    [Test]
    public void TakeBetterTerms_WhenAwaitingReconfirmationOrWithdrawn_KeepsAcceptedTerms()
    {
        var awaiting = Committed();
        awaiting.TakeBetterTerms(_v3);
        var withdrawn = Committed();
        withdrawn.Withdraw(_beforeDeadline, _now, _deadline);
        withdrawn.TakeBetterTerms(new CommitmentTerms(1, "Grade A", 15_000m));
        Assert.Multiple(() =>
        {
            Assert.That(awaiting.AcceptedMemberPurchasePrice, Is.EqualTo(12_000m));
            Assert.That(awaiting.AcceptedTermsVersion, Is.EqualTo(1));
            Assert.That(withdrawn.AcceptedMemberPurchasePrice, Is.EqualTo(12_000m));
        });
    }

    [Test]
    public void Reconfirm_PresentedVersionStale_FailsTermsChanged()
    {
        var commitment = Committed();
        var result = commitment.Reconfirm(2, _v3, null, _beforeDeadline, _now, _deadline, false, false);
        Assert.That(result.Error.Code, Is.EqualTo("OutputCommitment.TermsChanged"));
        Assert.That(commitment.AcceptedTermsVersion, Is.EqualTo(1));
    }

    [Test]
    public void Reconfirm_WhenCurrent_FailsNoReconfirmationNeeded()
    {
        var commitment = Committed();
        var result = commitment.Reconfirm(1, _v1, null, _beforeDeadline, _now, _deadline, false, false);
        Assert.That(result.Error.Code, Is.EqualTo("OutputCommitment.NoReconfirmationNeeded"));
    }

    [Test]
    public void Reconfirm_Withdrawn_FailsAlreadyWithdrawn()
    {
        var commitment = Committed();
        commitment.Withdraw(_beforeDeadline, _now, _deadline);
        var result = commitment.Reconfirm(3, _v3, null, _beforeDeadline, _now, _deadline, false, false);
        Assert.That(result.Error.Code, Is.EqualTo("OutputCommitment.AlreadyWithdrawn"));
    }

    [TestCase(150)]
    [TestCase(40)]
    public void Reconfirm_BeforeDeadline_AnyPositiveQuantity(int quantity)
    {
        var commitment = Committed();
        var result = commitment.Reconfirm(3, _v3, quantity, _beforeDeadline, _now, _deadline, false, true);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(commitment.CommittedQuantity, Is.EqualTo((decimal)quantity));
    }

    [TestCase(false, false, 40, null)]
    [TestCase(false, false, 150, "OutputCommitment.ResponseDeadlineExpired")]
    [TestCase(false, true, 40, "OutputCommitment.ResponseDeadlineExpired")]
    [TestCase(true, false, 40, null)]
    [TestCase(true, false, 150, "OutputCommitment.SupplyRequestClosed")]
    [TestCase(true, true, 40, "OutputCommitment.SupplyRequestClosed")]
    public void Reconfirm_AfterDeadlineOrClosed_OnlyDecreaseWithoutLots(bool closed, bool lots, int quantity, string? code)
    {
        var commitment = Committed();
        var today = closed ? _beforeDeadline : _afterDeadline;
        var result = commitment.Reconfirm(3, _v3, quantity, today, _now, _deadline, closed, lots);
        if (code is null)
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(commitment.CommittedQuantity, Is.EqualTo((decimal)quantity));
            return;
        }
        Assert.That(result.Error.Code, Is.EqualTo(code));
        Assert.Multiple(() =>
        {
            Assert.That(commitment.CommittedQuantity, Is.EqualTo(100m));
            Assert.That(commitment.AcceptedTermsVersion, Is.EqualTo(1));
        });
    }

    [TestCase("0", "OutputCommitment.QuantityMustBePositive")]
    [TestCase("1.00001", "OutputCommitment.QuantityPrecisionInvalid")]
    public void Reconfirm_InvalidQuantity_Fails(string quantity, string code)
    {
        var commitment = Committed();
        var result = commitment.Reconfirm(3, _v3, decimal.Parse(quantity, System.Globalization.CultureInfo.InvariantCulture),
            _beforeDeadline, _now, _deadline, false, false);
        Assert.That(result.Error.Code, Is.EqualTo(code));
    }

    [Test]
    public void Reconfirm_SameQuantityAfterDeadlineWithLots_Succeeds()
    {
        var commitment = Committed();
        var result = commitment.Reconfirm(3, _v3, 100m, _afterDeadline, _now, _deadline, false, true);
        Assert.That(result.IsSuccess, Is.True);
    }

    [Test]
    public void Revise_PendingCommitment_ReconfirmsAtCurrentVersion()
    {
        var commitment = Committed();
        var result = commitment.Revise(120m, _beforeDeadline, _now, _deadline, currentTerms: _v3, presentedTermsVersion: 3);
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(commitment.AcceptedTermsVersion, Is.EqualTo(3));
        Assert.That(commitment.AcceptedQualityCriteria, Is.EqualTo("Grade C"));
    }

    [Test]
    public void Revise_PresentedVersionStale_FailsTermsChanged()
    {
        var commitment = Committed();
        var result = commitment.Revise(120m, _beforeDeadline, _now, _deadline, currentTerms: _v3, presentedTermsVersion: 1);
        Assert.That(result.Error.Code, Is.EqualTo("OutputCommitment.TermsChanged"));
        Assert.That(commitment.CommittedQuantity, Is.EqualTo(100m));
    }

    [Test]
    public void Revise_WithoutPresentedVersion_UsesCurrent()
    {
        var commitment = Committed();
        Assert.That(commitment.Revise(120m, _beforeDeadline, _now, _deadline, currentTerms: _v3).IsSuccess, Is.True);
        Assert.That(commitment.AcceptedTermsVersion, Is.EqualTo(3));
    }

    [TestCase(false, false, null)]
    [TestCase(false, true, "OutputCommitment.ResponseDeadlineExpired")]
    [TestCase(true, false, null)]
    [TestCase(true, true, "OutputCommitment.SupplyRequestClosed")]
    public void Withdraw_AwaitingReconfirmation_AllowedPastDeadlineOrClosedWithoutLots(bool closed, bool lots, string? code)
    {
        var commitment = Committed();
        var result = commitment.Withdraw(_afterDeadline, _now, _deadline, currentTermsVersion: 2, requestClosed: closed, hasActiveLots: lots);
        if (code is null)
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(commitment.DeletedAt, Is.EqualTo(_now));
            return;
        }
        Assert.That(result.Error.Code, Is.EqualTo(code));
        Assert.That(commitment.DeletedAt, Is.Null);
    }

    [Test]
    public void Withdraw_PastDeadline_WhenCurrent_FailsResponseDeadlineExpired()
    {
        var commitment = Committed();
        var result = commitment.Withdraw(_afterDeadline, _now, _deadline, currentTermsVersion: 1, requestClosed: false, hasActiveLots: false);
        Assert.That(result.Error.Code, Is.EqualTo("OutputCommitment.ResponseDeadlineExpired"));
    }
}
