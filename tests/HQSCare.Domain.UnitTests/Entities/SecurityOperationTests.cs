using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using NUnit.Framework;

namespace HQSCare.Domain.UnitTests.Entities;

[TestFixture]
public sealed class SecurityOperationTests
{
    private static readonly DateTimeOffset _now = new(2026, 11, 9, 6, 0, 0, TimeSpan.Zero);

    private static SecurityOperation Create(SecurityOperationType type = SecurityOperationType.Unlock)
        => SecurityOperation.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), type, new string('A', 64), " Verified request ", _now);

    [TestCase(SecurityOperationType.Unlock, SecurityOperationState.NotRequired, SecurityOperationState.IntentRecorded)]
    [TestCase(SecurityOperationType.ResetAccess, SecurityOperationState.IntentRecorded, SecurityOperationState.NotRequired)]
    [TestCase(SecurityOperationType.Deactivate, SecurityOperationState.IntentRecorded, SecurityOperationState.NotRequired)]
    public void Create_ValidInput_RecordsBoundIntent(
        SecurityOperationType type, SecurityOperationState revocation, SecurityOperationState unlock)
    {
        var operation = Create(type);
        Assert.Multiple(() =>
        {
            Assert.That(operation.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(operation.ActorId, Is.Not.EqualTo(Guid.Empty));
            Assert.That(operation.TargetUserId, Is.Not.EqualTo(Guid.Empty));
            Assert.That(operation.Type, Is.EqualTo(type));
            Assert.That(operation.Fingerprint, Is.EqualTo(new string('a', 64)));
            Assert.That(operation.Reason, Is.EqualTo("Verified request"));
            Assert.That(operation.CreatedAt, Is.EqualTo(_now));
            Assert.That(operation.RevocationCutoff, Is.EqualTo(_now));
            Assert.That(operation.RevocationState, Is.EqualTo(revocation));
            Assert.That(operation.UnlockState, Is.EqualTo(unlock));
            Assert.That(operation.BusinessCommittedAt, Is.Null);
            Assert.That(operation.RowVersion, Is.Empty);
        });
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(2)]
    public void Create_EmptyIdentifier_RejectsInvariantViolation(int index)
    {
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        ids[index] = Guid.Empty;
        Assert.That(() => SecurityOperation.Create(ids[0], ids[1], ids[2], SecurityOperationType.Unlock,
            new string('a', 64), "Verified", _now), Throws.ArgumentException);
    }

    [TestCase("")]
    [TestCase(" ")]
    [TestCase("invalid")]
    [TestCase("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    public void Create_InvalidFingerprint_RejectsInvariantViolation(string fingerprint)
        => Assert.That(() => SecurityOperation.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            SecurityOperationType.Unlock, fingerprint, "Verified", _now), Throws.ArgumentException);

    [TestCase(null)]
    [TestCase("")]
    [TestCase(" ")]
    public void Create_EmptyReason_RejectsInvariantViolation(string? reason)
        => Assert.That(() => SecurityOperation.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            SecurityOperationType.Unlock, new string('a', 64), reason!, _now), Throws.InstanceOf<ArgumentException>());

    [Test]
    public void Create_OversizedReason_RejectsInvariantViolation()
        => Assert.That(() => SecurityOperation.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            SecurityOperationType.Unlock, new string('a', 64), new string('r', 501), _now), Throws.ArgumentException);

    [Test]
    public void Create_InvalidType_RejectsInvariantViolation()
        => Assert.That(() => Create((SecurityOperationType)99), Throws.TypeOf<ArgumentOutOfRangeException>());

    [Test]
    public void Matches_RequiresActorTargetTypeAndFingerprint()
    {
        var operation = Create();
        Assert.Multiple(() =>
        {
            Assert.That(operation.Matches(operation.ActorId, operation.TargetUserId, operation.Type, new string('A', 64)), Is.True);
            Assert.That(operation.Matches(Guid.NewGuid(), operation.TargetUserId, operation.Type, operation.Fingerprint), Is.False);
            Assert.That(operation.Matches(operation.ActorId, Guid.NewGuid(), operation.Type, operation.Fingerprint), Is.False);
            Assert.That(operation.Matches(operation.ActorId, operation.TargetUserId, SecurityOperationType.ResetAccess, operation.Fingerprint), Is.False);
            Assert.That(operation.Matches(operation.ActorId, operation.TargetUserId, operation.Type, new string('b', 64)), Is.False);
        });
    }

    [TestCase(SecurityOperationState.DispatchStarted)]
    [TestCase(SecurityOperationState.Applied)]
    [TestCase(SecurityOperationState.NoChange)]
    [TestCase(SecurityOperationState.Rejected)]
    [TestCase(SecurityOperationState.Unknown)]
    public void StartDispatch_AfterClaimOrOutcome_NeverClaimsAgain(SecurityOperationState state)
    {
        var operation = Create();
        var dispatch = operation.StartDispatch(SecurityOperationStep.Unlock, _now);
        if (state != SecurityOperationState.DispatchStarted)
        {
            operation.CompleteStep(SecurityOperationStep.Unlock, state, _now.AddSeconds(1));
        }

        Assert.Multiple(() =>
        {
            Assert.That(dispatch.State, Is.EqualTo(SecurityOperationState.DispatchStarted));
            Assert.That(dispatch.OperationId, Is.EqualTo(operation.Id));
            Assert.That(operation.UnlockDispatchedAt, Is.EqualTo(_now));
            Assert.That(() => operation.StartDispatch(SecurityOperationStep.Unlock, _now.AddSeconds(2)), Throws.InvalidOperationException);
            Assert.That(operation.RevocationCutoff, Is.EqualTo(_now));
        });
    }

    [Test]
    public void CompleteStep_BeforeDispatch_DoesNotInventSuccess()
        => Assert.That(() => Create().CompleteStep(SecurityOperationStep.Unlock, SecurityOperationState.Applied, _now),
            Throws.InvalidOperationException);

    [TestCase(SecurityOperationState.NotRequired)]
    [TestCase(SecurityOperationState.IntentRecorded)]
    [TestCase(SecurityOperationState.DispatchStarted)]
    [TestCase((SecurityOperationState)99)]
    public void CompleteStep_InvalidOutcome_RejectsTransition(SecurityOperationState outcome)
    {
        var operation = Create();
        operation.StartDispatch(SecurityOperationStep.Unlock, _now);
        Assert.That(() => operation.CompleteStep(SecurityOperationStep.Unlock, outcome, _now), Throws.InvalidOperationException);
    }

    [Test]
    public void CompleteStep_UnknownWithLaterReceipt_AllowsEvidenceButNotRedispatch()
    {
        var operation = Create();
        operation.StartDispatch(SecurityOperationStep.Unlock, _now);
        operation.CompleteStep(SecurityOperationStep.Unlock, SecurityOperationState.Unknown, _now.AddSeconds(1));
        Assert.That(() => operation.CompleteStep(SecurityOperationStep.Unlock, SecurityOperationState.Unknown, _now.AddSeconds(2)),
            Throws.InvalidOperationException);
        var outcome = operation.CompleteStep(SecurityOperationStep.Unlock, SecurityOperationState.Applied, _now.AddSeconds(3));
        Assert.Multiple(() =>
        {
            Assert.That(operation.UnlockState, Is.EqualTo(SecurityOperationState.Applied));
            Assert.That(outcome.State, Is.EqualTo(SecurityOperationState.Applied));
            Assert.That(() => operation.CompleteStep(SecurityOperationStep.Unlock, SecurityOperationState.Applied, _now.AddSeconds(4)),
                Throws.InvalidOperationException);
        });
    }

    [Test]
    public void RecordBusinessCommit_ResetRequiresRevocationAndCreatesUnlockIntentOnce()
    {
        var operation = Create(SecurityOperationType.ResetAccess);
        Assert.That(() => operation.RecordBusinessCommit(_now), Throws.InvalidOperationException);
        operation.StartDispatch(SecurityOperationStep.Revocation, _now);
        operation.CompleteStep(SecurityOperationStep.Revocation, SecurityOperationState.Applied, _now.AddSeconds(1));
        var intent = operation.RecordBusinessCommit(_now.AddSeconds(2));
        Assert.Multiple(() =>
        {
            Assert.That(operation.BusinessCommittedAt, Is.EqualTo(_now.AddSeconds(2)));
            Assert.That(operation.UnlockState, Is.EqualTo(SecurityOperationState.IntentRecorded));
            Assert.That(intent, Is.Not.Null);
            Assert.That(intent!.Step, Is.EqualTo(SecurityOperationStep.Unlock));
            Assert.That(intent.State, Is.EqualTo(SecurityOperationState.IntentRecorded));
            Assert.That(() => operation.RecordBusinessCommit(_now.AddSeconds(3)), Throws.InvalidOperationException);
            Assert.That(operation.RevocationCutoff, Is.EqualTo(_now));
        });
    }

    [Test]
    public void RecordBusinessCommit_DeactivateDoesNotScheduleUnlock()
    {
        var operation = Create(SecurityOperationType.Deactivate);
        operation.StartDispatch(SecurityOperationStep.Revocation, _now);
        operation.CompleteStep(SecurityOperationStep.Revocation, SecurityOperationState.NoChange, _now);
        Assert.Multiple(() =>
        {
            Assert.That(operation.RecordBusinessCommit(_now), Is.Null);
            Assert.That(operation.UnlockState, Is.EqualTo(SecurityOperationState.NotRequired));
            Assert.That(() => operation.StartDispatch(SecurityOperationStep.Unlock, _now), Throws.InvalidOperationException);
        });
    }

    [Test]
    public void InvalidStepsAndTimes_RejectInvariantViolations()
    {
        var operation = Create();
        Assert.Multiple(() =>
        {
            Assert.That(() => operation.GetState((SecurityOperationStep)99), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => operation.StartDispatch(SecurityOperationStep.Unlock, _now.AddSeconds(-1)), Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => operation.RecordBusinessCommit(_now), Throws.InvalidOperationException);
        });
        operation.StartDispatch(SecurityOperationStep.Unlock, _now);
        Assert.That(() => operation.CompleteStep(SecurityOperationStep.Unlock, SecurityOperationState.Applied, _now.AddSeconds(-1)),
            Throws.TypeOf<ArgumentOutOfRangeException>());
    }

    [Test]
    public void SecurityOperationEvent_ValidInput_IsCorrelatedAndUtc()
    {
        var id = Guid.NewGuid();
        var entry = SecurityOperationEvent.Create(id, SecurityOperationStep.Unlock, SecurityOperationState.IntentRecorded,
            _now.ToOffset(TimeSpan.FromHours(7)));
        Assert.Multiple(() =>
        {
            Assert.That(entry.Id, Is.Not.EqualTo(Guid.Empty));
            Assert.That(entry.OperationId, Is.EqualTo(id));
            Assert.That(entry.Step, Is.EqualTo(SecurityOperationStep.Unlock));
            Assert.That(entry.State, Is.EqualTo(SecurityOperationState.IntentRecorded));
            Assert.That(entry.OccurredAt.Offset, Is.EqualTo(TimeSpan.Zero));
            Assert.That(entry.OccurredAt, Is.EqualTo(_now));
        });
    }

    [Test]
    public void SecurityOperationEvent_InvalidInput_RejectsInvariantViolations()
    {
        Assert.Multiple(() =>
        {
            Assert.That(() => SecurityOperationEvent.Create(Guid.Empty, SecurityOperationStep.Unlock, SecurityOperationState.Applied, _now),
                Throws.ArgumentException);
            Assert.That(() => SecurityOperationEvent.Create(Guid.NewGuid(), (SecurityOperationStep)99, SecurityOperationState.Applied, _now),
                Throws.TypeOf<ArgumentOutOfRangeException>());
            Assert.That(() => SecurityOperationEvent.Create(Guid.NewGuid(), SecurityOperationStep.Unlock, SecurityOperationState.NotRequired, _now),
                Throws.TypeOf<ArgumentOutOfRangeException>());
        });
    }
}
