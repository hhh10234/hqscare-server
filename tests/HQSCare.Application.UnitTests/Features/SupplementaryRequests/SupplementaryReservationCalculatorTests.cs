using NUnit.Framework;
using HQSCare.Application.Features.SupplementaryRequests.Common;

namespace HQSCare.Application.UnitTests.Features.SupplementaryRequests;

[TestFixture]
public class SupplementaryReservationCalculatorTests
{
    private static readonly DateOnly _today = new(2026, 11, 20);

    [TestCase(60, 40, 0, 0, true, 40, 0, "UTC-FE02-033")]
    [TestCase(60, 40, 40, 40, true, 40, 0, "UTC-FE02-034")]
    [TestCase(60, 40, 40, 40, false, 40, 0, "UTC-FE02-010")]
    [TestCase(90, 40, 40, 0, true, 0, 10, "UTC-FE02-011")]
    [TestCase(60, 40, 20, 20, true, 40, 0, "UTC-FE02-012")]
    [TestCase(60, 40, 20, 20, false, 20, 20, "UTC-FE02-013")]
    [TestCase(70, 40, 20, 0, true, 20, 10, "UTC-FE02-035")]
    [TestCase(70, 40, 20, 0, false, 0, 30, "UTC-FE02-036")]
    public void Calculate_ApprovedReservationVector_ReturnsExpectedTotals(
        decimal accepted, decimal additional, decimal delivered, decimal pending, bool active,
        decimal expectedReserved, decimal expectedAvailable, string caseId)
    {
        var deadline = active ? _today : _today.AddDays(-1);
        var result = SupplementaryReservationCalculator.Calculate(100m, accepted,
            [new SupplementaryReservationSnapshot(additional, delivered, pending, deadline)], _today);
        Assert.Multiple(() =>
        {
            Assert.That(result.ReservedQuantity, Is.EqualTo(expectedReserved), caseId);
            Assert.That(result.AvailableQuantity, Is.EqualTo(expectedAvailable), caseId);
        });
    }

    [Test]
    public void Calculate_AcceptedAboveRequired_ClampsAvailableToZero()
    {
        var result = SupplementaryReservationCalculator.Calculate(100m, 110m, [], _today);
        Assert.Multiple(() =>
        {
            Assert.That(result.ReservedQuantity, Is.Zero);
            Assert.That(result.AvailableQuantity, Is.Zero);
        });
    }

    [Test]
    public void Calculate_MultipleRequests_SumsIndependentReservations()
    {
        var result = SupplementaryReservationCalculator.Calculate(100m, 20m,
            [
                new SupplementaryReservationSnapshot(40m, 20m, 10m, _today),
                new SupplementaryReservationSnapshot(30m, 10m, 10m, _today.AddDays(-1))
            ], _today);
        Assert.Multiple(() =>
        {
            Assert.That(result.ReservedQuantity, Is.EqualTo(40m));
            Assert.That(result.AvailableQuantity, Is.EqualTo(40m));
        });
    }

    [Test]
    public void Calculate_NegativeRequired_Throws()
        => Assert.Throws<ArgumentOutOfRangeException>(() => SupplementaryReservationCalculator.Calculate(-1m, 0m, [], _today));

    [Test]
    public void Calculate_NegativeAccepted_Throws()
        => Assert.Throws<ArgumentOutOfRangeException>(() => SupplementaryReservationCalculator.Calculate(100m, -1m, [], _today));

    [Test]
    public void Calculate_NullRequests_Throws()
        => Assert.Throws<ArgumentNullException>(() => SupplementaryReservationCalculator.Calculate(100m, 20m, null!, _today));

    [Test]
    public void Calculate_ZeroAdditional_Throws()
        => Assert.Throws<ArgumentOutOfRangeException>(() => SupplementaryReservationCalculator.Calculate(100m, 20m,
            [new SupplementaryReservationSnapshot(0m, 0m, 0m, _today)], _today));

    [Test]
    public void Calculate_NegativeDelivered_Throws()
        => Assert.Throws<ArgumentOutOfRangeException>(() => SupplementaryReservationCalculator.Calculate(100m, 20m,
            [new SupplementaryReservationSnapshot(40m, -1m, 0m, _today)], _today));

    [Test]
    public void Calculate_NegativePending_Throws()
        => Assert.Throws<ArgumentOutOfRangeException>(() => SupplementaryReservationCalculator.Calculate(100m, 20m,
            [new SupplementaryReservationSnapshot(40m, 20m, -1m, _today)], _today));

    [Test]
    public void Calculate_PendingExceedsDelivered_RejectsInvalidSnapshot()
        => Assert.Throws<ArgumentOutOfRangeException>(() => SupplementaryReservationCalculator.Calculate(100m, 20m,
            [new SupplementaryReservationSnapshot(40m, 20m, 21m, _today)], _today));
}
