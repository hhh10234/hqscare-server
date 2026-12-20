using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Features.Users.Common;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Users;

[TestFixture]
public sealed class SecurityOperationCoordinatorTests
{
    private FakeCurrentUser _actor = null!;
    private FakeUserRepository _users = null!;
    private IntentStore _store = null!;
    private SecurityOperationCoordinator _coordinator = null!;
    private User _target = null!;
    private SecurityOperationRequest _request = null!;

    [SetUp]
    public void SetUp()
    {
        _actor = new FakeCurrentUser(Guid.NewGuid(), roles: [Roles.CooperativeRepresentative]);
        _users = new FakeUserRepository();
        _target = User.Create("owner", "owner@example.test", "hash", "Owner", role: Roles.OrchardOwner);
        typeof(User).GetProperty(nameof(User.RowVersion))!.SetValue(_target, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
        _users.Users.Add(_target);
        _store = new IntentStore(_actor.Id);
        _coordinator = new SecurityOperationCoordinator(_store, _users, _actor);
        _request = new SecurityOperationRequest(Guid.NewGuid(), _target.Id, SecurityOperationType.Unlock, "Verified identity", null);
    }

    [Test]
    public async Task Prepare_NewUnlock_RecordsNormalizedIntent()
    {
        var result = await _coordinator.PrepareAsync(_request with { Reason = " Verified identity " }, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Value.IsReplay, Is.False);
            Assert.That(_store.Writes, Is.EqualTo(1));
            Assert.That(_store.Reason, Is.EqualTo("Verified identity"));
            Assert.That(result.Value.Operation.Fingerprint, Has.Length.EqualTo(64));
        });
    }

    [Test]
    public async Task Prepare_CompletedUnlock_ReplaysBeforeMissingTargetLookup()
    {
        await SeedAsync();
        _store.Operation = _store.Operation! with { UnlockState = SecurityOperationState.Applied };
        _users.Users.Clear();

        var result = await _coordinator.PrepareAsync(_request with { Reason = " Verified identity " }, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.IsReplay, Is.True);
        Assert.That(_store.Writes, Is.EqualTo(1));
    }

    [TestCase("actor")]
    [TestCase("target")]
    [TestCase("type")]
    [TestCase("reason")]
    [TestCase("version")]
    public async Task Prepare_DifferentBinding_ReturnsConflictWithoutNewIntent(string difference)
    {
        await SeedAsync();
        var request = difference switch
        {
            "target" => _request with { TargetUserId = Guid.NewGuid() },
            "type" => _request with { Type = SecurityOperationType.ResetAccess },
            "reason" => _request with { Reason = "Different reason" },
            "version" => _request with { OriginalTargetRowVersion = new byte[8] },
            _ => _request
        };
        if (difference == "actor")
        {
            _store.Operation = _store.Operation! with { ActorId = Guid.NewGuid() };
        }

        var result = await _coordinator.PrepareAsync(request, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(SecurityOperationErrors.BindingConflict));
        Assert.That(_store.Writes, Is.EqualTo(1));
    }

    [TestCase(SecurityOperationState.IntentRecorded, "SecurityOperation.Pending")]
    [TestCase(SecurityOperationState.DispatchStarted, "SecurityOperation.Pending")]
    [TestCase(SecurityOperationState.Unknown, "SecurityOperation.Pending")]
    [TestCase(SecurityOperationState.NoChange, "User.AccountNotLocked")]
    [TestCase(SecurityOperationState.Rejected, "Common.ConcurrencyConflict")]
    public async Task Prepare_ExistingUnlock_DoesNotAcquireDispatchRights(SecurityOperationState state, string code)
    {
        await SeedAsync();
        _store.Operation = _store.Operation! with { UnlockState = state };

        var result = await _coordinator.PrepareAsync(_request, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(code));
        Assert.That(_store.Writes, Is.EqualTo(1));
    }

    [TestCase(SecurityOperationState.IntentRecorded, "SecurityOperation.Pending")]
    [TestCase(SecurityOperationState.Unknown, "SecurityOperation.Pending")]
    [TestCase(SecurityOperationState.Applied, "SecurityOperation.CredentialAlreadyIssued")]
    [TestCase(SecurityOperationState.NoChange, "SecurityOperation.CredentialAlreadyIssued")]
    public async Task Prepare_ResetAfterBusinessCommit_NeverReturnsCredentialOrExecutionRights(
        SecurityOperationState unlockState, string code)
    {
        _request = _request with { Type = SecurityOperationType.ResetAccess, OriginalTargetRowVersion = _target.RowVersion.ToArray() };
        await SeedAsync();
        _store.Operation = _store.Operation! with
        {
            Type = SecurityOperationType.ResetAccess,
            BusinessCommittedAt = _store.Operation.CreatedAt,
            RevocationState = SecurityOperationState.Applied,
            UnlockState = unlockState
        };
        _users.Users.Clear();

        var result = await _coordinator.PrepareAsync(_request, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(code));
    }

    [Test]
    public async Task Prepare_CompletedDeactivate_ReplaysBeforeVersionAndTargetLookup()
    {
        _request = _request with { Type = SecurityOperationType.Deactivate, OriginalTargetRowVersion = _target.RowVersion.ToArray() };
        await SeedAsync();
        _store.Operation = _store.Operation! with
        {
            Type = SecurityOperationType.Deactivate,
            BusinessCommittedAt = _store.Operation.CreatedAt,
            RevocationState = SecurityOperationState.Applied
        };
        _users.Users.Clear();

        var result = await _coordinator.PrepareAsync(_request, CancellationToken.None);

        Assert.That(result.IsSuccess, Is.True);
        Assert.That(result.Value.IsReplay, Is.True);
    }

    [TestCase(SecurityOperationType.ResetAccess)]
    [TestCase(SecurityOperationType.Deactivate)]
    public async Task Prepare_ConfirmedRevocationWithoutBusinessCommit_DoesNotResumeOldRequest(SecurityOperationType type)
    {
        _request = _request with { Type = type, OriginalTargetRowVersion = _target.RowVersion.ToArray() };
        await SeedAsync();
        _store.Operation = _store.Operation! with { RevocationState = SecurityOperationState.Applied };

        var result = await _coordinator.PrepareAsync(_request, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(SecurityOperationErrors.Pending));
    }

    [Test]
    public async Task Prepare_Cancelled_DoesNotReadOrWriteStore()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        Assert.That(async () => await _coordinator.PrepareAsync(_request, cancellation.Token), Throws.TypeOf<OperationCanceledException>());
        Assert.Multiple(() =>
        {
            Assert.That(_store.Reads, Is.Zero);
            Assert.That(_store.Writes, Is.Zero);
        });
    }

    [Test]
    public async Task Prepare_RaceLosesIntentInsert_ReturnsPendingNotExecutionRights()
    {
        _store.LoseInsert = true;

        var result = await _coordinator.PrepareAsync(_request, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(SecurityOperationErrors.Pending));
    }

    [Test]
    public async Task Prepare_NotRepresentative_DoesNotReadOrWriteStore()
    {
        var coordinator = new SecurityOperationCoordinator(_store, _users,
            new FakeCurrentUser(Guid.NewGuid(), roles: [Roles.OrchardOwner]));

        var result = await coordinator.PrepareAsync(_request, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(SecurityOperationErrors.NotAuthorized));
            Assert.That(_store.Reads, Is.Zero);
            Assert.That(_store.Writes, Is.Zero);
        });
    }

    [TestCase("missing", "User.NotFound")]
    [TestCase("role", "User.CannotModifyNonOrchardOwner")]
    [TestCase("inactive", "User.AccountInactive")]
    [TestCase("version", "Common.ConcurrencyConflict")]
    public async Task Prepare_InvalidTarget_DoesNotRecordIntent(string invalidity, string code)
    {
        if (invalidity == "missing")
        {
            _users.Users.Clear();
        }
        else if (invalidity == "role")
        {
            _users.Users.Clear();
            _target = User.Create("admin", "admin@example.test", "hash", "Admin", role: Roles.CooperativeRepresentative);
            _users.Users.Add(_target);
            _request = _request with { TargetUserId = _target.Id };
        }
        else if (invalidity == "inactive")
        {
            _target.Deactivate(DateTimeOffset.UnixEpoch);
        }
        else
        {
            _request = _request with { Type = SecurityOperationType.ResetAccess, OriginalTargetRowVersion = new byte[8] };
        }

        var result = await _coordinator.PrepareAsync(_request, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(code));
        Assert.That(_store.Writes, Is.Zero);
    }

    private async Task SeedAsync()
    {
        var seeded = await _coordinator.PrepareAsync(_request, CancellationToken.None);
        Assert.That(seeded.IsSuccess, Is.True);
    }

    private sealed class IntentStore(Guid actorId) : ISecurityOperationStore
    {
        public SecurityOperationSnapshot? Operation { get; set; }
        public bool LoseInsert { get; set; }
        public int Reads { get; private set; }
        public int Writes { get; private set; }
        public string? Reason { get; private set; }

        public Task<SecurityOperationSnapshot?> FindAsync(Guid operationId, CancellationToken ct)
        {
            Reads++;
            return Task.FromResult(Operation?.Id == operationId ? Operation : null);
        }

        public Task<(bool Created, SecurityOperationSnapshot Operation)> RecordIntentAsync(
            Guid operationId, Guid targetUserId, SecurityOperationType type, string fingerprint, string reason, CancellationToken ct)
        {
            Writes++;
            Reason = reason;
            Operation = new SecurityOperationSnapshot(operationId, actorId, targetUserId, type, fingerprint,
                DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, null,
                type == SecurityOperationType.Unlock ? SecurityOperationState.NotRequired : SecurityOperationState.IntentRecorded,
                type == SecurityOperationType.Unlock ? SecurityOperationState.IntentRecorded : SecurityOperationState.NotRequired,
                null, null, new byte[8]);
            return Task.FromResult((!LoseInsert, Operation));
        }

        public Task<bool> TryClaimAsync(Guid operationId, SecurityOperationStep operationStep, byte[] originalRowVersion, CancellationToken ct)
            => throw new InvalidOperationException("Preparation must not claim dispatch.");

        public Task<bool> RecordOutcomeAsync(Guid operationId, SecurityOperationStep operationStep, SecurityOperationState outcome, CancellationToken ct)
            => throw new InvalidOperationException("Preparation must not manufacture an outcome.");
    }
}
