using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Account.Commands.ConfirmEmailVerification;
using HQSCare.Application.Features.Account.Commands.RequestEmailVerification;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Account;

[TestFixture]
public sealed class EmailVerificationCommandTests
{
    private static readonly DateTimeOffset _now = new(2026, 11, 25, 8, 30, 0, TimeSpan.Zero);
    private FakeUserRepository _users = null!;
    private FakeChangeHistoryRepository _history = null!;
    private RecordingVerifications _verifications = null!;
    private User _actor = null!;

    [SetUp]
    public void SetUp()
    {
        _users = new FakeUserRepository();
        _history = new FakeChangeHistoryRepository();
        _verifications = new RecordingVerifications();
        _actor = User.Create("verify_actor", "actor@example.com", "test_hash", "Actor Name");
        _users.Users.Add(_actor);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Handle_WhenActorMissing_ReturnsNotFoundWithoutCallingService(bool confirm)
    {
        _users.Users.Clear();

        var result = await HandleAsync(confirm, _actor.RowVersion);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(UserErrors.NotFound(_actor.Id)));
            Assert.That(_verifications.Calls, Is.Zero);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Handle_WhenVersionStale_ReturnsConflictWithoutCallingService(bool confirm)
    {
        var result = await HandleAsync(confirm, [9]);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
            Assert.That(_verifications.Calls, Is.Zero);
        });
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Handle_WhenEmailAlreadyVerified_ReturnsAlreadyVerifiedWithoutCallingService(bool confirm)
    {
        _actor.MarkEmailVerified(_now.AddDays(-1));

        var result = await HandleAsync(confirm, _actor.RowVersion);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(UserErrors.EmailAlreadyVerified));
            Assert.That(_verifications.Calls, Is.Zero);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Request_WhenCooldownActive_ReturnsCooldown()
    {
        _verifications.Accept = false;

        var result = await HandleAsync(false, _actor.RowVersion);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(UserErrors.EmailVerificationCooldown));
            Assert.That(_verifications.Calls, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Request_WhenAccepted_SendsToCurrentEmailBoundToActorAndVersion()
    {
        using var cancellation = new CancellationTokenSource();

        var result = await HandleAsync(false, _actor.RowVersion, cancellation.Token);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_verifications.ActorId, Is.EqualTo(_actor.Id));
            Assert.That(_verifications.Email, Is.EqualTo("actor@example.com"));
            Assert.That(_verifications.Version, Is.EqualTo(_actor.RowVersion));
            Assert.That(_verifications.Token, Is.EqualTo(cancellation.Token));
            Assert.That(_actor.EmailVerifiedAt, Is.Null);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Confirm_WhenCodeRejected_ReturnsInvalidCodeWithoutMutating()
    {
        _verifications.Accept = false;

        var result = await HandleAsync(true, _actor.RowVersion);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(UserErrors.InvalidEmailVerificationCode));
            Assert.That(_actor.EmailVerifiedAt, Is.Null);
            Assert.That(_history.Histories, Is.Empty);
        });
    }

    [Test]
    public async Task Confirm_WhenCodeAccepted_MarksVerifiedAndAudits()
    {
        var result = await HandleAsync(true, _actor.RowVersion);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_verifications.Email, Is.EqualTo("actor@example.com"));
            Assert.That(_verifications.Code, Is.EqualTo("123456"));
            Assert.That(_actor.EmailVerifiedAt, Is.EqualTo(_now));
            Assert.That(_history.Histories, Has.Count.EqualTo(1));
        });
        Assert.Multiple(() =>
        {
            Assert.That(_history.Histories[0].ChangedFields, Is.EqualTo("EmailVerifiedAt"));
            Assert.That(_history.Histories[0].ChangedBy, Is.EqualTo(_actor.Id));
            Assert.That(_history.Histories[0].EntityId, Is.EqualTo(_actor.Id));
        });
    }

    [Test]
    public void Validate_WhenRowVersionMissing_UsesCatalogCodes()
    {
        var request = new RequestEmailVerificationCommandValidator().Validate(new RequestEmailVerificationCommand(null!));
        var confirm = new ConfirmEmailVerificationCommandValidator().Validate(new ConfirmEmailVerificationCommand(null!, null!));

        Assert.Multiple(() =>
        {
            Assert.That(request.Errors.Select(e => e.ErrorCode), Does.Contain(UserValidationCodes.RowVersionRequired));
            Assert.That(confirm.Errors.Select(e => e.ErrorCode), Does.Contain(UserValidationCodes.RowVersionRequired));
            Assert.That(confirm.Errors.Select(e => e.ErrorCode), Does.Contain(UserValidationCodes.CodeRequired));
        });
    }

    [TestCase("12345")]
    [TestCase("abcdef")]
    [TestCase("1234567")]
    public void Validate_WhenCodeMalformed_ReturnsInvalidFormat(string code)
    {
        var result = new ConfirmEmailVerificationCommandValidator().Validate(new ConfirmEmailVerificationCommand(code, [1]));

        Assert.That(result.Errors.Select(e => e.ErrorCode), Does.Contain(UserValidationCodes.CodeInvalidFormat));
    }

    [Test]
    public void Validate_WhenCodeHasSurroundingSpaces_IsValidAfterTrim()
    {
        var command = new ConfirmEmailVerificationCommand(" 123456 ", [1]);

        var result = new ConfirmEmailVerificationCommandValidator().Validate(command);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsValid, Is.True);
            Assert.That(command.Code, Is.EqualTo("123456"));
        });
    }

    private Task<Result> HandleAsync(bool confirm, byte[] version, CancellationToken ct = default)
    {
        var currentUser = new FakeCurrentUser(_actor.Id);
        return confirm
            ? new ConfirmEmailVerificationCommandHandler(_users, currentUser, _verifications, _history, new FakeTimeProvider(_now))
                .Handle(new ConfirmEmailVerificationCommand("123456", version), ct)
            : new RequestEmailVerificationCommandHandler(_users, currentUser, _verifications)
                .Handle(new RequestEmailVerificationCommand(version), ct);
    }

    private sealed class RecordingVerifications : IEmailVerificationService
    {
        public bool Accept { get; set; } = true;
        public int Calls { get; private set; }
        public Guid ActorId { get; private set; }
        public string? Email { get; private set; }
        public byte[]? Version { get; private set; }
        public string? Code { get; private set; }
        public CancellationToken Token { get; private set; }

        public Task<bool> TrySendCodeAsync(Guid actorId, string email, byte[] rowVersion, CancellationToken ct = default)
        {
            Calls++;
            ActorId = actorId;
            Email = email;
            Version = rowVersion;
            Token = ct;
            return Task.FromResult(Accept);
        }

        public Task<bool> VerifyAndConsumeAsync(Guid actorId, string email, byte[] rowVersion, string code, CancellationToken ct = default)
        {
            Code = code;
            return TrySendCodeAsync(actorId, email, rowVersion, ct);
        }
    }
}
