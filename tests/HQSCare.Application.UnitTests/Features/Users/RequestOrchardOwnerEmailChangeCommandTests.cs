using FluentValidation.TestHelper;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Users.Commands.RequestOrchardOwnerEmailChange;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Users;

[TestFixture]
public sealed class RequestOrchardOwnerEmailChangeCommandTests
{
    private static readonly DateTimeOffset _now = new(2026, 11, 26, 2, 0, 0, TimeSpan.Zero);
    private FakeUserRepository _users = null!;
    private FakeChangeHistoryRepository _history = null!;
    private RecordingEmailChanges _changes = null!;
    private FakeCurrentUser _representative = null!;
    private User _owner = null!;

    [SetUp]
    public void SetUp()
    {
        _users = new FakeUserRepository();
        _history = new FakeChangeHistoryRepository();
        _changes = new RecordingEmailChanges();
        _representative = new FakeCurrentUser(Guid.NewGuid());
        _owner = User.Create("owner_change", "old@example.com", "hash", "Owner Name", "0901111111", Roles.OrchardOwner);
        _owner.MarkEmailVerified(_now.AddDays(-2));
        _users.Users.Add(_owner);
    }

    [Test]
    public async Task Handle_WhenTargetMissing_ReturnsNotFoundWithoutSending()
    {
        var result = await HandleAsync(Guid.NewGuid(), "new@example.com", _owner.RowVersion);

        AssertRejected(result, UserErrors.NotFoundCode);
    }

    [Test]
    public async Task Handle_WhenTargetIsNotOrchardOwner_ReturnsCannotModify()
    {
        var representative = User.Create("rep_target", "rep@example.com", "hash", "Rep", "0902222222", Roles.CooperativeRepresentative);
        _users.Users.Add(representative);

        var result = await HandleAsync(representative.Id, "new@example.com", representative.RowVersion);

        AssertRejected(result, UserErrors.CannotModifyNonOrchardOwner.Code);
    }

    [Test]
    public async Task Handle_WhenVersionStale_ReturnsConflictBeforeCheckingStatus()
    {
        _owner.Deactivate(_now);

        var result = await HandleAsync(_owner.Id, "new@example.com", [9]);

        AssertRejected(result, CommonErrors.ConcurrencyConflict.Code);
    }

    [Test]
    public async Task Handle_WhenTargetInactive_ReturnsAccountInactive()
    {
        _owner.Deactivate(_now);

        var result = await HandleAsync(_owner.Id, "new@example.com", _owner.RowVersion);

        AssertRejected(result, UserErrors.AccountInactive.Code);
    }

    [Test]
    public async Task Handle_WhenEmailUnchanged_ReturnsEmailUnchanged()
    {
        var result = await HandleAsync(_owner.Id, "  OLD@example.com ", _owner.RowVersion);

        AssertRejected(result, UserErrors.EmailUnchanged.Code);
    }

    [Test]
    public async Task Handle_WhenEmailBelongsToAnotherUser_ReturnsEmailAlreadyExists()
    {
        _users.Users.Add(User.Create("other_owner", "taken@example.com", "hash", "Other", "0903333333", Roles.OrchardOwner));

        var result = await HandleAsync(_owner.Id, "taken@example.com", _owner.RowVersion);

        AssertRejected(result, UserErrors.EmailAlreadyExists.Code);
    }

    [Test]
    public async Task Handle_WhenCooldownActive_ReturnsCooldownWithoutAudit()
    {
        _changes.Accept = false;

        var result = await HandleAsync(_owner.Id, "new@example.com", _owner.RowVersion);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error.Code, Is.EqualTo(UserErrors.EmailChangeCooldown.Code));
            Assert.That(_changes.Calls, Is.EqualTo(1));
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenValid_SendsToNewEmailForTargetAndAuditsIntentWithoutChangingOwner()
    {
        using var cancellation = new CancellationTokenSource();
        var version = _owner.RowVersion;
        var verifiedAt = _owner.EmailVerifiedAt;

        var result = await HandleAsync(_owner.Id, "  NEW@Example.com ", version, "  Owner asked by phone  ", cancellation.Token);

        Assert.That(result.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(_changes.AccountId, Is.EqualTo(_owner.Id));
            Assert.That(_changes.Email, Is.EqualTo("new@example.com"));
            Assert.That(_changes.Version, Is.EqualTo(version));
            Assert.That(_changes.InitiatedBy, Is.EqualTo(_representative.Id));
            Assert.That(_changes.Token, Is.EqualTo(cancellation.Token));
            Assert.That(_owner.Email, Is.EqualTo("old@example.com"));
            Assert.That(_owner.EmailVerifiedAt, Is.EqualTo(verifiedAt));
            Assert.That(_history.Histories, Has.Count.EqualTo(1));
        });
        var audit = _history.Histories[0];
        Assert.Multiple(() =>
        {
            Assert.That(audit.Action, Is.EqualTo("Update"));
            Assert.That(audit.ChangedFields, Is.EqualTo("PendingEmail"));
            Assert.That(audit.EntityId, Is.EqualTo(_owner.Id));
            Assert.That(audit.ChangedBy, Is.EqualTo(_representative.Id));
            Assert.That(audit.Reason, Is.EqualTo("Owner asked by phone"));
            Assert.That(audit.OldValues, Does.Contain("old@example.com"));
            Assert.That(audit.NewValues, Does.Contain("new@example.com"));
            Assert.That(audit.ChangedAt, Is.EqualTo(_now));
        });
    }

    [TestCase(null, UserValidationCodes.ReasonRequired)]
    [TestCase("", UserValidationCodes.ReasonRequired)]
    [TestCase("   ", UserValidationCodes.ReasonRequired)]
    public void Validate_WhenReasonMissing_ReturnsReasonRequired(string? reason, string code)
    {
        var command = new RequestOrchardOwnerEmailChangeCommand(Guid.NewGuid(), "new@example.com", reason, [1]);

        new RequestOrchardOwnerEmailChangeCommandValidator().TestValidate(command)
            .ShouldHaveValidationErrorFor(x => x.Reason).WithErrorCode(code);
    }

    [Test]
    public void Validate_WhenReasonTooLong_ReturnsReasonTooLong()
    {
        var command = new RequestOrchardOwnerEmailChangeCommand(Guid.NewGuid(), "new@example.com", new string('R', 501), [1]);

        new RequestOrchardOwnerEmailChangeCommandValidator().TestValidate(command)
            .ShouldHaveValidationErrorFor(x => x.Reason).WithErrorCode(UserValidationCodes.ReasonTooLong);
    }

    [TestCase(null, UserValidationCodes.EmailRequired)]
    [TestCase("   ", UserValidationCodes.EmailRequired)]
    [TestCase("invalid", UserValidationCodes.EmailInvalidFormat)]
    public void Validate_WhenEmailInvalid_ReturnsCatalogCode(string? email, string code)
    {
        var command = new RequestOrchardOwnerEmailChangeCommand(Guid.NewGuid(), email!, "Reason", [1]);

        new RequestOrchardOwnerEmailChangeCommandValidator().TestValidate(command)
            .ShouldHaveValidationErrorFor(x => x.Email).WithErrorCode(code);
    }

    [Test]
    public void Validate_WhenEmailTooLongOrIdsMissing_ReturnsCatalogCodes()
    {
        var command = new RequestOrchardOwnerEmailChangeCommand(Guid.Empty,
            new string('a', User.MaxEmailLength) + "@example.com", "Reason", []);

        var result = new RequestOrchardOwnerEmailChangeCommandValidator().TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Email).WithErrorCode(UserValidationCodes.EmailTooLong);
        result.ShouldHaveValidationErrorFor(x => x.TargetUserId).WithErrorCode(UserValidationCodes.IdRequired);
        result.ShouldHaveValidationErrorFor(x => x.RowVersion).WithErrorCode(UserValidationCodes.RowVersionRequired);
    }

    [Test]
    public void Validate_WhenReasonIsExactly500Chars_IsValid()
    {
        var command = new RequestOrchardOwnerEmailChangeCommand(Guid.NewGuid(), "new@example.com", new string('R', 500), [1]);

        new RequestOrchardOwnerEmailChangeCommandValidator().TestValidate(command).ShouldNotHaveAnyValidationErrors();
    }

    private void AssertRejected(Result result, string code)
    {
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(code));
            Assert.That(_changes.Calls, Is.Zero);
            Assert.That(_history.Histories, Is.Empty);
            Assert.That(_owner.Email, Is.EqualTo("old@example.com"));
        });
    }

    private Task<Result> HandleAsync(Guid targetId, string email, byte[] version, string? reason = "Owner asked by phone", CancellationToken ct = default)
        => new RequestOrchardOwnerEmailChangeCommandHandler(_users, _changes, _history, _representative, new FakeTimeProvider(_now))
            .Handle(new RequestOrchardOwnerEmailChangeCommand(targetId, email, reason, version), ct);

    private sealed class RecordingEmailChanges : IRecoveryEmailChangeService
    {
        public bool Accept { get; set; } = true;
        public int Calls { get; private set; }
        public Guid AccountId { get; private set; }
        public string? Email { get; private set; }
        public byte[]? Version { get; private set; }
        public Guid? InitiatedBy { get; private set; }
        public CancellationToken Token { get; private set; }

        public Task<bool> TrySendCodeAsync(Guid actorId, string email, byte[] rowVersion, Guid? initiatedBy, CancellationToken ct = default)
        {
            Calls++;
            AccountId = actorId;
            Email = email;
            Version = rowVersion;
            InitiatedBy = initiatedBy;
            Token = ct;
            return Task.FromResult(Accept);
        }

        public Task<EmailChangeVerification> VerifyAndConsumeAsync(Guid actorId, string email, byte[] rowVersion, string code, CancellationToken ct = default)
            => throw new InvalidOperationException("Initiating an email change must not consume a code.");
    }
}
