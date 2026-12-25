using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

// UC-097 to UC-099, GBR-149 to GBR-152 (AMENDMENT-v0.9 §5).
[TestFixture]
public sealed class SettlementStatementTests
{
    private static readonly DateOnly _today = new(2026, 12, 22);
    private static readonly DateTimeOffset _now = new(2026, 12, 22, 3, 0, 0, TimeSpan.Zero);
    private static readonly Guid _lotA = Guid.NewGuid();
    private static readonly Guid _lotB = Guid.NewGuid();
    private static readonly Guid _advance = Guid.NewGuid();

    // Sale 1 000 000 + 500 000, service fee 50 000, one input advance of 300 000.
    private static SettlementSource Source(decimal advancePrice = 30_000m) => new(
        [new SettlementLineInput(SettlementLineKind.Sale, _lotA, 50m, 20_000m), new SettlementLineInput(SettlementLineKind.Sale, _lotB, 25m, 20_000m)],
        [new ServiceFeeInput("Mango", 50m, 1_000m)], [new InputAdvanceInput(_advance, "NPK - Campaign 1", 10m, advancePrice)]);

    private static SettlementStatement Draft(SettlementSource? source = null, SettlementStatementKind kind = SettlementStatementKind.Original) =>
        SettlementStatement.CreateDraft(Guid.NewGuid(), Guid.NewGuid(), kind, source ?? Source());

    private static SettlementStatement Issued()
    {
        var statement = Draft();
        Assert.That(statement.Issue("C-BK01", _now).IsSuccess, Is.True);
        return statement;
    }

    [Test]
    public void Draft_AddsUpAmounts()
    {
        var statement = Draft();
        Assert.Multiple(() =>
        {
            Assert.That(statement.SaleAmount, Is.EqualTo(1_500_000m));
            Assert.That(statement.DeductionAmount, Is.EqualTo(350_000m));
            Assert.That(statement.PayableAmount, Is.EqualTo(1_150_000m));
            Assert.That(statement.OutstandingBalance, Is.Zero);
        });
    }

    [Test]
    public void LineAmounts_AreRoundedToWholeVnd()
    {
        var statement = Draft(new SettlementSource([new SettlementLineInput(SettlementLineKind.Sale, _lotA, 1.5m, 0.33m), new SettlementLineInput(SettlementLineKind.Sale, _lotB, 1m, 2.5m)], [], []));
        Assert.That(statement.Lines.Select(l => l.Amount), Is.EqualTo([0m, 3m]));
        Assert.That(statement.SaleAmount, Is.EqualTo(3m));
    }

    [Test]
    public void DeductionsAboveSale_LeaveNothingToPayAndABalance()
    {
        var statement = Draft();
        Assert.That(statement.AdjustDeductions([], [new OtherDeductionInput(" Transport ", 1_200_000m)]).IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(statement.PayableAmount, Is.Zero);
            Assert.That(statement.OutstandingBalance, Is.EqualTo(50_000m));
            Assert.That(statement.Deductions.Single(d => d.Kind == SettlementDeductionKind.Other).Description, Is.EqualTo("Transport"));
        });
    }

    [Test]
    public void Refresh_KeepsWhatTheCooperativeEntered()
    {
        var statement = Draft();
        Assert.That(statement.AdjustDeductions([_advance], [new OtherDeductionInput("Transport", 100_000m)]).IsSuccess, Is.True);
        Assert.That(statement.PayableAmount, Is.EqualTo(1_350_000m));
        Assert.That(statement.Refresh(Source(40_000m)).IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(statement.PayableAmount, Is.EqualTo(1_350_000m));
            Assert.That(statement.Deductions.Single(d => d.InputHandoverLineId == _advance).IsExcluded, Is.True);
            Assert.That(statement.Matches(Source(40_000m)), Is.True);
            Assert.That(statement.Matches(Source()), Is.False);
        });
    }

    [TestCase("unknown")]
    [TestCase("noText")]
    [TestCase("fraction")]
    [TestCase("zero")]
    public void AdjustDeductions_Invalid_ChangesNothing(string variant)
    {
        var statement = Draft();
        var result = statement.AdjustDeductions(variant == "unknown" ? [Guid.NewGuid()] : [], variant switch
        {
            "noText" => [new OtherDeductionInput(" ", 1m)],
            "fraction" => [new OtherDeductionInput("X", 1.5m)],
            "zero" => [new OtherDeductionInput("X", 0m)],
            _ => []
        });
        Assert.That(result.Error, Is.EqualTo(SettlementStatementErrors.DeductionInvalid));
        Assert.That(statement.PayableAmount, Is.EqualTo(1_150_000m));
    }

    [Test]
    public void Issue_LocksTheStatementAndClaimsIncludedAdvances()
    {
        var statement = Issued();
        Assert.Multiple(() =>
        {
            Assert.That(statement.StatementNumber, Is.EqualTo("C-BK01"));
            Assert.That(statement.Deductions.Single(d => d.InputHandoverLineId == _advance).ClaimedInputHandoverLineId, Is.EqualTo(_advance));
            Assert.That(statement.AdjustDeductions([], []).Error, Is.EqualTo(SettlementStatementErrors.InvalidStatus));
            Assert.That(statement.Refresh(Source()).Error, Is.EqualTo(SettlementStatementErrors.InvalidStatus));
            Assert.That(statement.Issue("C-BK02", _now).Error, Is.EqualTo(SettlementStatementErrors.InvalidStatus));
        });
    }

    [Test]
    public void Issue_ExcludedAdvance_IsNotClaimed()
    {
        var statement = Draft();
        statement.AdjustDeductions([_advance], []);
        statement.Issue("C-BK01", _now);
        Assert.That(statement.Deductions.All(d => d.ClaimedInputHandoverLineId is null), Is.True);
    }

    [Test]
    public void Dispute_NeedsAReasonAndBlocksPayment()
    {
        var statement = Issued();
        Assert.That(statement.Dispute(" ", _now).Error, Is.EqualTo(SettlementStatementErrors.ReasonRequired));
        Assert.That(statement.Dispute(" Wrong weight ", _now).IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(statement.DisputeReason, Is.EqualTo("Wrong weight"));
            Assert.That(statement.Confirm(_now).Error, Is.EqualTo(SettlementStatementErrors.InvalidStatus));
            Assert.That(statement.RecordPayment(_today, SettlementPaymentMethod.Cash, "PC-1", _today, _today, _now).Error, Is.EqualTo(SettlementStatementErrors.NotConfirmed));
        });
    }

    // D6: every sent statement can be withdrawn until it is paid, which frees its input advances.
    [TestCase(SettlementStatementStatus.Draft, false)]
    [TestCase(SettlementStatementStatus.Issued, true)]
    [TestCase(SettlementStatementStatus.Disputed, true)]
    [TestCase(SettlementStatementStatus.Confirmed, true)]
    [TestCase(SettlementStatementStatus.Paid, false)]
    public void Cancel_UntilPaid(SettlementStatementStatus status, bool allowed)
    {
        var statement = status == SettlementStatementStatus.Draft ? Draft() : Issued();
        if (status == SettlementStatementStatus.Disputed)
        {
            statement.Dispute("Wrong weight", _now);
        }
        if (status is SettlementStatementStatus.Confirmed or SettlementStatementStatus.Paid)
        {
            statement.Confirm(_now);
        }
        if (status == SettlementStatementStatus.Paid)
        {
            Assert.That(statement.RecordPayment(_today, SettlementPaymentMethod.Cash, "PC-1", _today, _today, _now).IsSuccess, Is.True);
        }
        Assert.That(statement.Status, Is.EqualTo(status));

        var result = statement.Cancel("Wrong price", _now);

        Assert.That(result.IsSuccess ? null : result.Error.Code, Is.EqualTo(allowed ? null : SettlementStatementErrors.InvalidStatusCode));
        if (allowed)
        {
            Assert.That(statement.IsActive, Is.False);
            Assert.That(statement.Deductions.All(d => d.ClaimedInputHandoverLineId is null), Is.True);
        }
    }

    [TestCase(0, "CK-1", null)]
    [TestCase(1, "CK-1", SettlementStatementErrors.PaymentInvalidCode)]
    [TestCase(-3, "CK-1", SettlementStatementErrors.PaymentInvalidCode)]
    [TestCase(0, " ", SettlementStatementErrors.PaymentInvalidCode)]
    public void RecordPayment_ChecksDateAndReference(int dayOffset, string reference, string? code)
    {
        var statement = Issued();
        statement.Confirm(_now);
        var result = statement.RecordPayment(_today.AddDays(dayOffset), SettlementPaymentMethod.BankTransfer, reference, _today.AddDays(-2), _today, _now);
        Assert.That(result.IsSuccess ? null : result.Error.Code, Is.EqualTo(code));
        Assert.That(statement.Status, Is.EqualTo(code is null ? SettlementStatementStatus.Paid : SettlementStatementStatus.Confirmed));
    }

    // D8: 1 500 000 sold - 50 000 fee - 100 000 other = 1 350 000 of revenue; the input advance is a cost of the orchard already.
    [Test]
    public void Revenue_SplitsBySeasonAndLeavesInputAdvancesOut()
    {
        var statement = Draft();
        statement.AdjustDeductions([], [new OtherDeductionInput("Transport", 100_000m)]);
        var (seasonA, seasonB) = (Guid.NewGuid(), Guid.NewGuid());
        var revenue = statement.RevenueBySeason(new Dictionary<Guid, Guid> { [_lotA] = seasonA, [_lotB] = seasonB }).ToDictionary(r => r.CropSeasonId, r => r.Amount);
        Assert.Multiple(() =>
        {
            Assert.That(revenue[seasonA], Is.EqualTo(900_000m));
            Assert.That(revenue[seasonB], Is.EqualTo(450_000m));
        });
    }

    [Test]
    public void Revenue_RoundingDifference_StaysInTheTotal()
    {
        var statement = Draft(new SettlementSource([new SettlementLineInput(SettlementLineKind.Sale, _lotA, 1m, 1_000m), new SettlementLineInput(SettlementLineKind.Sale, _lotB, 2m, 1_000m)],
            [new ServiceFeeInput("Mango", 1m, 100m)], []));
        var revenue = statement.RevenueBySeason(new Dictionary<Guid, Guid> { [_lotA] = Guid.NewGuid(), [_lotB] = Guid.NewGuid() });
        Assert.That(revenue.Sum(r => r.Amount), Is.EqualTo(2_900m));
    }

    [Test]
    public void Revenue_Adjustment_IsNegativeButOrdinaryStatementsNeverAre()
    {
        var seasons = new Dictionary<Guid, Guid> { [_lotA] = Guid.NewGuid() };
        var adjustment = Draft(new SettlementSource([new SettlementLineInput(SettlementLineKind.Sale, _lotA, -5m, 20_000m)], [new ServiceFeeInput("Mango", -5m, 1_000m)], []),
            SettlementStatementKind.Adjustment);
        var ordinary = Draft(new SettlementSource([new SettlementLineInput(SettlementLineKind.Sale, _lotA, 1m, 1_000m)], [], []));
        ordinary.AdjustDeductions([], [new OtherDeductionInput("Transport", 5_000m)]);
        Assert.Multiple(() =>
        {
            Assert.That(adjustment.PayableAmount, Is.Zero);
            Assert.That(adjustment.OutstandingBalance, Is.EqualTo(95_000m));
            Assert.That(adjustment.RevenueBySeason(seasons).Single().Amount, Is.EqualTo(-95_000m));
            Assert.That(ordinary.RevenueBySeason(seasons), Is.Empty);
        });
    }
}
