using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Auth.Commands.ConfirmPasswordReset;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Auth;

[TestFixture]
public class ConfirmPasswordResetCommandHandlerTests
{
    private FakeUserRepository _userRepository = null!;
    private FakePasswordResetCodeService _codeService = null!;
    private FakeTokenRevocationService _tokenRevocationService = null!;
    private FakePasswordHasher _passwordHasher = null!;
    private FakeTimeProvider _timeProvider = null!;
    private RecordingLogger<ConfirmPasswordResetCommandHandler> _logger = null!;
    private ConfirmPasswordResetCommandHandler _handler = null!;
    private DateTimeOffset _now;

    [SetUp]
    public void SetUp()
    {
        _now = new DateTimeOffset(2026, 10, 26, 10, 0, 0, TimeSpan.Zero);
        _timeProvider = new FakeTimeProvider(_now);
        _userRepository = new FakeUserRepository();
        _codeService = new FakePasswordResetCodeService();
        _tokenRevocationService = new FakeTokenRevocationService();
        _passwordHasher = new FakePasswordHasher();
        _logger = new RecordingLogger<ConfirmPasswordResetCommandHandler>();

        _handler = new ConfirmPasswordResetCommandHandler(
            _userRepository,
            _codeService,
            _tokenRevocationService,
            _passwordHasher,
            _timeProvider,
            _logger);
    }

    [Test]
    public async Task Handle_WhenUserDoesNotExist_ReturnsInvalidPasswordResetCode()
    {
        var command = new ConfirmPasswordResetCommand("nonexistent@hqscare.com", "123456", "NewPassword123!");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(AuthErrors.InvalidPasswordResetCode));
        });
    }

    [Test]
    public async Task Handle_WhenUserIsInactive_ReturnsInvalidPasswordResetCode()
    {
        var user = User.Create("inactive_user", "inactive@hqscare.com", "old_hash", "Inactive User");
        user.Deactivate(_now);
        await _userRepository.AddAsync(user);

        var command = new ConfirmPasswordResetCommand("inactive@hqscare.com", "123456", "NewPassword123!");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(AuthErrors.InvalidPasswordResetCode));
        });
    }

    [TestCase(PasswordResetVerifyResult.InvalidCode)]
    [TestCase(PasswordResetVerifyResult.NotFoundOrExpired)]
    [TestCase(PasswordResetVerifyResult.Exhausted)]
    public async Task Handle_WhenCodeVerificationFails_ReturnsInvalidPasswordResetCode(PasswordResetVerifyResult verifyResult)
    {
        var user = User.Create("active_user", "active@hqscare.com", "old_hash", "Active User");
        await _userRepository.AddAsync(user);

        _codeService.VerifyResult = verifyResult;

        var command = new ConfirmPasswordResetCommand("active@hqscare.com", "123456", "NewPassword123!");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(AuthErrors.InvalidPasswordResetCode));
            Assert.That(_tokenRevocationService.RevocationCutoffs.ContainsKey(user.Id), Is.False);
        });
    }

    [Test]
    public async Task Handle_WhenCodeValid_UpdatesPasswordAndRevokesAllSessions()
    {
        var user = User.Create("active_user", "active@hqscare.com", "old_hash", "Active User");
        await _userRepository.AddAsync(user);

        _codeService.VerifyResult = PasswordResetVerifyResult.Success;

        var command = new ConfirmPasswordResetCommand("Active@HqsCare.com", "123456", "NewPassword123!");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(user.PasswordHash, Is.EqualTo("hashed_NewPassword123!"));
            Assert.That(_tokenRevocationService.RevocationCutoffs.TryGetValue(user.Id, out var cutoff), Is.True);
            Assert.That(cutoff, Is.EqualTo(_now));
        });
    }
}
