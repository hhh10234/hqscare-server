using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public sealed class SecurityOperationHistoryTests
{
    private static readonly DateTimeOffset _now = new(2026, 11, 9, 7, 0, 0, TimeSpan.Zero);

    private static ChangeHistory Create(Guid? operationId, SecurityOperationHistoryStep? step)
        => ChangeHistory.Create("User", Guid.NewGuid(), "Update", "LockoutStatus", null, null,
            "Verified request", Guid.NewGuid(), ActorType.User, _now,
            securityOperationId: operationId, securityOperationStep: step);

    [TestCase(SecurityOperationHistoryStep.BusinessCommit)]
    [TestCase(SecurityOperationHistoryStep.Revocation)]
    [TestCase(SecurityOperationHistoryStep.Unlock)]
    public void Create_CorrelatedHistory_PreservesOperationAndStep(SecurityOperationHistoryStep step)
    {
        var id = Guid.NewGuid();
        var history = Create(id, step);
        Assert.Multiple(() =>
        {
            Assert.That(history.SecurityOperationId, Is.EqualTo(id));
            Assert.That(history.SecurityOperationStep, Is.EqualTo(step));
        });
    }

    [Test]
    public void Create_UncorrelatedHistory_RemainsSupported()
    {
        var history = Create(null, null);
        Assert.Multiple(() =>
        {
            Assert.That(history.SecurityOperationId, Is.Null);
            Assert.That(history.SecurityOperationStep, Is.Null);
        });
    }

    [Test]
    public void Create_InvalidCorrelation_RejectsPartialOrInvalidPair()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => Create(Guid.NewGuid(), null), Throws.ArgumentException);
            Assert.That(() => Create(null, SecurityOperationHistoryStep.Unlock), Throws.ArgumentException);
            Assert.That(() => Create(Guid.Empty, SecurityOperationHistoryStep.Unlock), Throws.ArgumentException);
            Assert.That(() => Create(Guid.NewGuid(), (SecurityOperationHistoryStep)99), Throws.ArgumentException);
        });
    }

    [Test]
    public void Reset_CommitAndUnlockDispatch_CannotPrecedeTheirPrerequisites()
    {
        var operation = SecurityOperation.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            SecurityOperationType.ResetAccess, new string('a', 64), "Verified request", _now);
        operation.StartDispatch(SecurityOperationStep.Revocation, _now);
        operation.CompleteStep(SecurityOperationStep.Revocation, SecurityOperationState.Applied, _now.AddSeconds(2));
        Assert.That(() => operation.RecordBusinessCommit(_now.AddSeconds(1)), Throws.TypeOf<ArgumentOutOfRangeException>());
        operation.RecordBusinessCommit(_now.AddSeconds(3));
        Assert.That(() => operation.StartDispatch(SecurityOperationStep.Unlock, _now.AddSeconds(2)),
            Throws.TypeOf<ArgumentOutOfRangeException>());
        operation.StartDispatch(SecurityOperationStep.Unlock, _now.AddSeconds(4));
        operation.CompleteStep(SecurityOperationStep.Unlock, SecurityOperationState.Unknown, _now.AddSeconds(6));
        Assert.That(() => operation.CompleteStep(SecurityOperationStep.Unlock, SecurityOperationState.Applied, _now.AddSeconds(5)),
            Throws.TypeOf<ArgumentOutOfRangeException>());
        operation.CompleteStep(SecurityOperationStep.Unlock, SecurityOperationState.Applied, _now.AddSeconds(7));
        Assert.Multiple(() =>
        {
            Assert.That(operation.RevocationCompletedAt, Is.EqualTo(_now.AddSeconds(2)));
            Assert.That(operation.UnlockCompletedAt, Is.EqualTo(_now.AddSeconds(7)));
        });
    }
}
