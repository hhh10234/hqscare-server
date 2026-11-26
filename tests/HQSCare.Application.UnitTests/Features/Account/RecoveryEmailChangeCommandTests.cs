using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Account.Commands.ConfirmRecoveryEmailChange;
using HQSCare.Application.Features.Account.Commands.RequestRecoveryEmailChange;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Account;

[TestFixture]
public sealed class RecoveryEmailChangeCommandTests
{
    private FakeUserRepository _users = null!;
    private FakeChangeHistoryRepository _history = null!;
    private RecordingEmailChanges _changes = null!;
    private User _actor = null!;

    [SetUp]
    public void SetUp()
    {
        _users = new FakeUserRepository();
        _history = new FakeChangeHistoryRepository();
        _changes = new RecordingEmailChanges();
        _actor = User.Create("email_actor", "original@example.com", "test_hash", "Original Name");
        _users.Users.Add(_actor);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Handle_WhenActorMissing_DoesNotCallEmailService(bool confirm)
    {
        _users.Users.Clear();
        var result = await HandleAsync(confirm, "new@example.com", _actor.RowVersion);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(UserErrors.NotFound(_actor.Id)));
            Assert.That(_changes.Calls, Is.Zero);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Handle_WhenVersionStale_DoesNotCallEmailService(bool confirm)
    {
        var result = await HandleAsync(confirm, "new@example.com", [9]);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
            Assert.That(_changes.Calls, Is.Zero);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Handle_WhenEmailTaken_DoesNotSendOrConsume(bool confirm)
    {
        _users.Users.Add(User.Create("other", "new@example.com", "test_hash", "Other User"));
        var result = await HandleAsync(confirm, "new@example.com", _actor.RowVersion);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(UserErrors.EmailAlreadyExists));
            Assert.That(_changes.Calls, Is.Zero);
            Assert.That(_actor.Email, Is.EqualTo("original@example.com"));
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Handle_WhenServiceRejects_DoesNotMutateOrAudit(bool confirm)
    {
        _changes.Accept = false;
        var result = await HandleAsync(confirm, "new@example.com", _actor.RowVersion);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(confirm ? UserErrors.InvalidEmailChangeCode : UserErrors.EmailChangeCooldown));
            Assert.That(_changes.Calls, Is.EqualTo(1));
            Assert.That(_actor.Email, Is.EqualTo("original@example.com"));
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Handle_WhenAccepted_BindsAuthenticatedActorAndOnlyConfirmationMutates(bool confirm)
    {
        using var cancellation = new CancellationTokenSource();
        var result = await HandleAsync(confirm, "  NEW@EXAMPLE.COM  ", _actor.RowVersion, cancellation.Token);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_changes.ActorId, Is.EqualTo(_actor.Id));
            Assert.That(_changes.Email, Is.EqualTo("new@example.com"));
            Assert.That(_changes.Version, Is.EqualTo(_actor.RowVersion));
            Assert.That(_changes.Token, Is.EqualTo(cancellation.Token));
            Assert.That(_actor.Email, Is.EqualTo(confirm ? "new@example.com" : "original@example.com"));
            Assert.That(_actor.FullName, Is.EqualTo("Original Name"));
            Assert.That(_history.Histories, Has.Count.EqualTo(confirm ? 1 : 0));
            Assert.That(_actor.EmailVerifiedAt.HasValue, Is.EqualTo(confirm));
        });
        if (confirm)
        {
            Assert.Multiple(() =>
            {
                Assert.That(_history.Histories[0].ChangedBy, Is.EqualTo(_actor.Id));
                Assert.That(_history.Histories[0].ChangedFields, Is.EqualTo("Email,EmailVerifiedAt"));
                Assert.That(_history.Histories[0].NewValues, Does.Contain("EmailVerifiedAt"));
            });
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Confirm_WhenChallengeCarriesInitiator_AuditsActorAndInitiator(bool initiatedByRepresentative)
    {
        var representativeId = Guid.NewGuid();
        _changes.InitiatedBy = initiatedByRepresentative ? representativeId : null;

        var result = await HandleAsync(true, "new@example.com", _actor.RowVersion);

        Assert.That(result.IsSuccess, Is.True);
        var audit = _history.Histories.Single();
        Assert.Multiple(() =>
        {
            Assert.That(audit.ChangedBy, Is.EqualTo(_actor.Id));
            Assert.That(audit.NewValues, initiatedByRepresentative
                ? Does.Contain(representativeId.ToString())
                : Does.Not.Contain("InitiatedBy"));
            Assert.That(audit.Reason, initiatedByRepresentative
                ? Does.Contain("representative")
                : Does.Not.Contain("representative"));
        });
    }

    [Test]
    public async Task Request_WhenOwnerRequestsOwnChange_RecordsNoInitiator()
    {
        _changes.InitiatorSeen = Guid.NewGuid();

        var result = await HandleAsync(false, "new@example.com", _actor.RowVersion);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_changes.InitiatorSeen, Is.Null);
        });
    }

    [Test]
    public async Task Confirm_WhenEmailUnchanged_ConsumesCodeWithoutAudit()
    {
        var result = await HandleAsync(true, _actor.Email, _actor.RowVersion);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_changes.Calls, Is.EqualTo(1));
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_actor.EmailVerifiedAt, Is.Null);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Validate_WhenRequiredFieldsMissing_UsesCatalogCodes(bool confirm)
    {
        var errors = confirm
            ? new ConfirmRecoveryEmailChangeCommandValidator().Validate(new ConfirmRecoveryEmailChangeCommand(null!, null!, null!)).Errors
            : new RequestRecoveryEmailChangeCommandValidator().Validate(new RequestRecoveryEmailChangeCommand(null!, null!)).Errors;
        Assert.Multiple(() =>
        {
            Assert.That(errors.Select(e => e.ErrorCode), Does.Contain(UserValidationCodes.EmailRequired));
            Assert.That(errors.Select(e => e.ErrorCode), Does.Contain(UserValidationCodes.RowVersionRequired));
        });
        if (confirm)
        {
            Assert.That(errors.Select(e => e.ErrorCode), Does.Contain(UserValidationCodes.CodeRequired));
        }
    }

    [TestCase("12345")]
    [TestCase("abcdef")]
    [TestCase("1234567")]
    public void Validate_WhenCodeMalformed_ReturnsCatalogCode(string code)
    {
        var result = new ConfirmRecoveryEmailChangeCommandValidator().Validate(
            new ConfirmRecoveryEmailChangeCommand("new@example.com", code, [1]));
        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Contain(UserValidationCodes.CodeInvalidFormat));
    }

    [Test]
    public void Validate_WhenNormalizedValidInputs_HasNoErrors()
    {
        var command = new ConfirmRecoveryEmailChangeCommand("  NEW@EXAMPLE.COM  ", " 123456 ", [1]);
        var result = new ConfirmRecoveryEmailChangeCommandValidator().Validate(command);
        Assert.Multiple(() =>
        {
            Assert.That(result.IsValid, Is.True);
            Assert.That(command.Email, Is.EqualTo("new@example.com"));
        });
    }

    private Task<HQSCare.Domain.Common.Result> HandleAsync(bool confirm, string email, byte[] version, CancellationToken ct = default)
    {
        var currentUser = new FakeCurrentUser(_actor.Id);
        return confirm
            ? new ConfirmRecoveryEmailChangeCommandHandler(_users, currentUser, _changes, _history, TimeProvider.System)
                .Handle(new ConfirmRecoveryEmailChangeCommand(email, "123456", version), ct)
            : new RequestRecoveryEmailChangeCommandHandler(_users, currentUser, _changes)
                .Handle(new RequestRecoveryEmailChangeCommand(email, version), ct);
    }

    private sealed class RecordingEmailChanges : IRecoveryEmailChangeService
    {
        public bool Accept { get; set; } = true;
        public int Calls { get; private set; }
        public Guid ActorId { get; private set; }
        public string? Email { get; private set; }
        public byte[]? Version { get; private set; }
        public CancellationToken Token { get; private set; }

        public Guid? InitiatedBy { get; set; }
        public Guid? InitiatorSeen { get; set; }

        public Task<bool> TrySendCodeAsync(Guid actorId, string email, byte[] rowVersion, Guid? initiatedBy, CancellationToken ct = default)
        {
            InitiatorSeen = initiatedBy;
            return RecordAsync(actorId, email, rowVersion, ct);
        }

        public async Task<EmailChangeVerification> VerifyAndConsumeAsync(Guid actorId, string email, byte[] rowVersion, string code, CancellationToken ct = default)
            => new(await RecordAsync(actorId, email, rowVersion, ct), InitiatedBy);

        private Task<bool> RecordAsync(Guid actorId, string email, byte[] rowVersion, CancellationToken ct)
        {
            Calls++;
            ActorId = actorId;
            Email = email;
            Version = rowVersion;
            Token = ct;
            return Task.FromResult(Accept);
        }
    }
}
