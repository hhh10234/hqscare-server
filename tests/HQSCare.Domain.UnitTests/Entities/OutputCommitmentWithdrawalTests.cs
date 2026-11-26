using HQSCare.Domain.Entities;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public class OutputCommitmentWithdrawalTests
{
    [Test]
    public void Withdraw_PreservesHistoryAndPreventsReactivation()
    {
        var day = new DateOnly(2026, 11, 17);
        var now = new DateTimeOffset(2026, 11, 17, 8, 0, 0, TimeSpan.Zero);
        var commitment = OutputCommitment.Create(Guid.NewGuid(), Guid.NewGuid(), 25m, day, now, day, "Original note").Value;
        var id = commitment.Id;
        Assert.That(commitment.Withdraw(day, now, day).IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(commitment.Id, Is.EqualTo(id));
            Assert.That(commitment.CommittedQuantity, Is.EqualTo(25m));
            Assert.That(commitment.Notes, Is.EqualTo("Original note"));
            Assert.That(commitment.DeletedAt, Is.EqualTo(now));
            Assert.That(commitment.Withdraw(day, now.AddMinutes(1), day).Error.Code, Is.EqualTo("OutputCommitment.AlreadyWithdrawn"));
            Assert.That(commitment.Revise(50m, day, now, day).Error.Code, Is.EqualTo("OutputCommitment.AlreadyWithdrawn"));
            Assert.That(commitment.CommittedQuantity, Is.EqualTo(25m));
        });
    }

    [Test]
    public void Withdraw_ExpiredDeadline_DoesNotMutate()
    {
        var day = new DateOnly(2026, 11, 17);
        var now = new DateTimeOffset(2026, 11, 17, 8, 0, 0, TimeSpan.Zero);
        var commitment = OutputCommitment.Create(Guid.NewGuid(), Guid.NewGuid(), 25m, day, now, day).Value;
        var result = commitment.Withdraw(day.AddDays(1), now.AddDays(1), day);
        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo("OutputCommitment.ResponseDeadlineExpired"));
        Assert.That(commitment.DeletedAt, Is.Null);
    }
}
