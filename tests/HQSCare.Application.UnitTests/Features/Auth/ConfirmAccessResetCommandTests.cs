using FluentValidation.TestHelper;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Auth.Commands.ConfirmAccessReset;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Application.UnitTests.Features.Users;
using HQSCare.Domain.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Events;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;
using HQSCare.Application.Features.Auth.Validation;

namespace HQSCare.Application.UnitTests.Features.Auth;

[TestFixture]
public sealed class ConfirmAccessResetCommandTests
{
    private const string NewPassword = "BrandNewOwnerPassword123!";
    private FakeUserRepository _users = null!;
    private FakeChangeHistoryRepository _history = null!;
    private FakeTokenRevocationService _revocation = null!;
    private FakePasswordHasher _hasher = null!;
    private RecordingAccessResetTokens _tokens = null!;
    private FakeTimeProvider _clock = null!;
    private User _owner = null!;
    private string _token = null!;

    [SetUp]
    public async Task SetUp()
    {
        _users = new FakeUserRepository();
        _history = new FakeChangeHistoryRepository();
        _revocation = new FakeTokenRevocationService();
        _hasher = new FakePasswordHasher();
        _tokens = new RecordingAccessResetTokens();
        _clock = new FakeTimeProvider(new DateTimeOffset(2026, 11, 26, 4, 0, 0, TimeSpan.Zero));
        _owner = User.Create("reset_owner", "owner@test.com", _hasher.HashPassword("OldPassword123!"), "Owner");
        _owner.RequirePasswordChange();
        await _users.AddAsync(_owner);
        _token = AccessResetToken.Create(_owner.Id);
        await _tokens.IssueAsync(_owner.Id, AccessResetToken.Hash(_token), AccessResetToken.Binding(_owner.PasswordHash));
        await _tokens.ActivateAsync(_owner.Id, AccessResetToken.Hash(_token));
        _tokens.Calls.Clear();
    }

    [Test]
    public async Task Handle_WhenTokenValid_SetsNewPasswordClearsGateRevokesAndConsumesOnce()
    {
        var result = await HandleAsync(_token, NewPassword);

        Assert.That(result.IsSuccess, Is.True);
        var audit = _history.ChangeHistories.Single();
        Assert.Multiple(() =>
        {
            Assert.That(_owner.PasswordHash, Is.EqualTo(_hasher.HashPassword(NewPassword)));
            Assert.That(_owner.MustChangePassword, Is.False);
            Assert.That(_revocation.RevocationCutoffs.ContainsKey(_owner.Id), Is.True);
            Assert.That(_tokens.Challenges, Is.Empty);
            Assert.That(_tokens.Calls.Count(c => c == "consume"), Is.EqualTo(1));
            Assert.That(_owner.DomainEvents.OfType<UserPasswordChangedDomainEvent>().Count(), Is.EqualTo(1));
            Assert.That(_owner.DomainEvents.OfType<OrchardOwnerAccessResetDomainEvent>().Single().ResetTokenHash, Is.Null);
            Assert.That(audit.ChangedBy, Is.EqualTo(_owner.Id));
            Assert.That(audit.ChangedFields, Is.EqualTo("Password,MustChangePassword"));
            Assert.That(audit.NewValues ?? string.Empty, Does.Not.Contain(NewPassword));
            Assert.That(audit.NewValues ?? string.Empty, Does.Not.Contain(_token));
        });
    }

    [Test]
    public async Task Handle_WhenTokenUsedTwice_SecondAttemptIsRejected()
    {
        Assert.That((await HandleAsync(_token, NewPassword)).IsSuccess, Is.True);

        var second = await HandleAsync(_token, "AnotherOwnerPassword123!");

        Assert.That(second.Error, Is.EqualTo(UserErrors.InvalidAccessResetToken));
    }

    [TestCase("unknown")]
    [TestCase("inactive-challenge")]
    [TestCase("binding-changed")]
    [TestCase("owner-inactive")]
    [TestCase("owner-missing")]
    public async Task Handle_WhenTokenCannotBeUsed_ReturnsSingleSafeErrorWithoutChangingPassword(string variant)
    {
        var token = _token;
        var originalHash = _owner.PasswordHash;
        switch (variant)
        {
            case "unknown":
                token = AccessResetToken.Create(_owner.Id);
                break;
            case "inactive-challenge":
                await _tokens.IssueAsync(_owner.Id, AccessResetToken.Hash(_token), AccessResetToken.Binding(_owner.PasswordHash));
                break;
            case "binding-changed":
                _owner.ChangePassword(_hasher.HashPassword("ChangedElsewhere123!"), _clock.GetUtcNow());
                originalHash = _owner.PasswordHash;
                break;
            case "owner-inactive":
                _owner.Deactivate(_clock.GetUtcNow());
                break;
            case "owner-missing":
                _users.Users.Clear();
                break;
        }

        var result = await HandleAsync(token, NewPassword);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(UserErrors.InvalidAccessResetToken));
            Assert.That(_owner.PasswordHash, Is.EqualTo(originalHash));
            Assert.That(_history.ChangeHistories, Is.Empty);
            Assert.That(_revocation.RevocationCutoffs, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenNewPasswordEqualsCurrent_RejectsAndKeepsLinkUsable()
    {
        var result = await HandleAsync(_token, "OldPassword123!");

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.TypeOf<ValidationError>());
            Assert.That(((ValidationError)result.Error).ValidationErrors.Single().Code, Is.EqualTo(UserValidationCodes.NewPasswordSameAsCurrent));
            Assert.That(_tokens.Calls, Does.Not.Contain("consume"));
            Assert.That(_tokens.Challenges.ContainsKey(_owner.Id), Is.True);
        });
        Assert.That((await HandleAsync(_token, NewPassword)).IsSuccess, Is.True);
    }

    [TestCase(null, AuthValidationCodes.AccessResetTokenRequired)]
    [TestCase("", AuthValidationCodes.AccessResetTokenRequired)]
    [TestCase("not-a-token", AuthValidationCodes.AccessResetTokenInvalidFormat)]
    public void Validate_WhenTokenMissingOrMalformed_ReturnsCatalogCode(string? token, string code)
    {
        new ConfirmAccessResetCommandValidator().TestValidate(new ConfirmAccessResetCommand(token!, NewPassword))
            .ShouldHaveValidationErrorFor(x => x.Token).WithErrorCode(code);
    }

    [Test]
    public void Validate_WhenPasswordWeak_UsesPasswordPolicyCodes()
    {
        var result = new ConfirmAccessResetCommandValidator().TestValidate(new ConfirmAccessResetCommand(_token, "short"));

        result.ShouldHaveValidationErrorFor(x => x.NewPassword);
        result.ShouldNotHaveValidationErrorFor(x => x.Token);
    }

    [Test]
    public void Token_RoundTripsUserAndHasEnoughEntropy()
    {
        var userId = Guid.NewGuid();
        var first = AccessResetToken.Create(userId);
        var second = AccessResetToken.Create(userId);

        Assert.Multiple(() =>
        {
            Assert.That(AccessResetToken.TryParse(first, out var parsed), Is.True);
            Assert.That(parsed, Is.EqualTo(userId));
            Assert.That(first, Is.Not.EqualTo(second));
            Assert.That(first.Split('.')[1], Has.Length.EqualTo(43), "32 random bytes in unpadded base64url.");
            Assert.That(AccessResetToken.Hash(first), Is.Not.EqualTo(AccessResetToken.Hash(second)));
            Assert.That(AccessResetToken.TryParse("abc.def", out _), Is.False);
        });
    }

    private Task<Result> HandleAsync(string token, string password)
        => new ConfirmAccessResetCommandHandler(_users, _tokens, _hasher, _revocation, _history, _clock)
            .Handle(new ConfirmAccessResetCommand(token, password), CancellationToken.None);
}
