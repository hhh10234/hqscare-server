using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Features.Auth.Commands.Login;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Auth;

[TestFixture]
public class LoginCommandTests
{
    private FakeUserRepository _userRepository;
    private FakePasswordChangeGateService _passwordChangeGateService;
    private FakePasswordHasher _passwordHasher;
    private FakeJwtTokenGenerator _jwtTokenGenerator;
    private FakeTimeProvider _timeProvider;
    private FakeLoginAttemptService _loginAttemptService;
    private FakeDummyHashProvider _dummyHashProvider;
    private FakeClientIpProvider _clientIpProvider;
    private SecurityLogCollector _securityLogCollector;
    private RecordingLogger<LoginCommandHandler> _logger;
    private TestServiceProvider _serviceProvider;
    private LoginCommandHandler _handler;
    private DateTimeOffset _now;

    [SetUp]
    public void SetUp()
    {
        _now = new DateTimeOffset(2026, 9, 22, 12, 0, 0, TimeSpan.Zero);
        _timeProvider = new FakeTimeProvider(_now);
        _userRepository = new FakeUserRepository();
        _passwordChangeGateService = new FakePasswordChangeGateService();
        _passwordHasher = new FakePasswordHasher();
        _jwtTokenGenerator = new FakeJwtTokenGenerator();
        _loginAttemptService = new FakeLoginAttemptService();
        _dummyHashProvider = new FakeDummyHashProvider();
        _clientIpProvider = new FakeClientIpProvider("192.168.1.100");
        _securityLogCollector = new SecurityLogCollector();
        _logger = new RecordingLogger<LoginCommandHandler>();

        _serviceProvider = new TestServiceProvider();
        _serviceProvider.Register<IUserRepository>(_userRepository);
        _serviceProvider.Register<IPasswordChangeGateService>(_passwordChangeGateService);
        _serviceProvider.Register<IPasswordHasher>(_passwordHasher);
        _serviceProvider.Register<IJwtTokenGenerator>(_jwtTokenGenerator);
        _serviceProvider.Register<TimeProvider>(_timeProvider);
        _serviceProvider.Register<ILoginAttemptService>(_loginAttemptService);
        _serviceProvider.Register<IDummyHashProvider>(_dummyHashProvider);
        _serviceProvider.Register<IClientIpProvider>(_clientIpProvider);
        _serviceProvider.Register<ISecurityLogCollector>(_securityLogCollector);
        _serviceProvider.Register<ILogger<LoginCommandHandler>>(_logger);

        _handler = TestHandlerFactory.Create<LoginCommandHandler>(_serviceProvider);
    }

    [Test]
    public async Task Login_WhenUserNotFound_ReturnsInvalidCredentials()
    {
        // Arrange
        var command = new LoginCommand("nonexistent_user", "Password123!");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(UserErrors.InvalidCredentials));
        });
    }

    [Test]
    public async Task Login_WhenUserDeactivated_ReturnsAccountLocked()
    {
        // Arrange
        var user = User.Create("locked_user", "locked@hqscare.com", "hashed_Password123!", "Locked User");
        user.Deactivate(_now);
        await _userRepository.AddAsync(user);

        var command = new LoginCommand("locked_user", "Password123!");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(UserErrors.AccountLocked));
        });
    }

    [Test]
    public async Task Login_WhenPasswordIncorrect_IncrementsFailureCountAndReturnsInvalidCredentials()
    {
        // Arrange
        var user = User.Create("test_user", "user@hqscare.com", "hashed_CorrectPassword123!", "User");
        await _userRepository.AddAsync(user);

        var command = new LoginCommand("test_user", "WrongPassword!");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(UserErrors.InvalidCredentials));
            Assert.That(_loginAttemptService.FailCounts["test_user"], Is.EqualTo(1));
            Assert.That(_loginAttemptService.LockedUsernames.Contains("test_user"), Is.False);
        });
    }

    [Test]
    public async Task Login_WhenPasswordIncorrect5thTime_LocksAccountFor15Minutes()
    {
        // Arrange
        var user = User.Create("test_user", "user@hqscare.com", "hashed_CorrectPassword123!", "User");
        await _userRepository.AddAsync(user);

        var command = new LoginCommand("test_user", "WrongPassword!");

        // Act: fail 5 times
        for (var i = 0; i < 4; i++)
        {
            await _handler.Handle(command, CancellationToken.None);
        }

        var result5th = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result5th.IsFailure, Is.True);
            Assert.That(result5th.Error, Is.EqualTo(UserErrors.AccountLockedTemporarily(15)));
            Assert.That(_loginAttemptService.LockedUsernames.Contains("test_user"), Is.True);
        });

        // Act: even with correct password during lockout, request is rejected
        var commandCorrect = new LoginCommand("test_user", "CorrectPassword123!");
        var resultDuringLockout = await _handler.Handle(commandCorrect, CancellationToken.None);
        Assert.That(resultDuringLockout.Error, Is.EqualTo(UserErrors.AccountLockedTemporarily(15)));
    }

    [Test]
    public async Task Login_WhenCredentialsValid_ReturnsSuccessAndResetsLockout()
    {
        // Arrange
        var user = User.Create("test_user", "user@hqscare.com", "hashed_CorrectPassword123!", "User");
        await _loginAttemptService.RecordFailureAsync("test_user"); // simulate prior failure
        await _userRepository.AddAsync(user);

        var command = new LoginCommand("test_user", "CorrectPassword123!");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.AccessToken, Is.Not.Empty);
            Assert.That(result.Value.RefreshToken, Is.Not.Empty);
            Assert.That(_loginAttemptService.FailCounts.ContainsKey("test_user"), Is.False);
            Assert.That(user.RefreshTokens, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Login_WithTemporaryPassword_ConsumesOnceAndRequiresPasswordChangeWithoutRedisKey()
    {
        var user = User.Create("temp_owner", "temp@hqscare.com", "old_hash", "Owner");
        user.SetTemporaryPassword(_passwordHasher.HashPassword("Temporary123!"), _now);
        await _userRepository.AddAsync(user);
        var command = new LoginCommand(user.Username, "Temporary123!");

        var first = await _handler.Handle(command, CancellationToken.None);
        var replay = await _handler.Handle(command, CancellationToken.None);

        Assert.That(first.IsSuccess, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(first.Value.MustChangePassword, Is.True);
            Assert.That(user.TemporaryPasswordConsumed, Is.True);
            Assert.That(replay.IsFailure, Is.True);
            Assert.That(replay.Error, Is.EqualTo(UserErrors.InvalidCredentials));
            Assert.That(user.RefreshTokens, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Login_WhenUserHasExpiredTokens_CleansUpExpiredTokensAndKeepsNonExpiredTokens()
    {
        // Arrange
        var user = User.Create("test_user", "user@hqscare.com", "hashed_CorrectPassword123!", "User");

        var expiredToken = RefreshToken.Create(user.Id, "expired_hash", _now.AddDays(-1), _now.AddDays(-8), sessionId: Guid.NewGuid());
        var revokedNonExpiredToken = RefreshToken.Create(user.Id, "revoked_hash", _now.AddDays(2), _now.AddDays(-5), sessionId: Guid.NewGuid());
        revokedNonExpiredToken.Revoke(_now.AddDays(-1));

        user.AddRefreshToken(expiredToken);
        user.AddRefreshToken(revokedNonExpiredToken);

        await _userRepository.AddAsync(user);

        var command = new LoginCommand("test_user", "CorrectPassword123!");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            // Expired token was removed; revoked non-expired token was kept; new token was added => total 2 tokens
            Assert.That(user.RefreshTokens, Has.Count.EqualTo(2));
            Assert.That(user.RefreshTokens.Any(t => t.TokenHash == "expired_hash"), Is.False);
            Assert.That(user.RefreshTokens.Any(t => t.TokenHash == "revoked_hash"), Is.True);
        });
    }

    #region Security Event Logging Tests

    [Test]
    public async Task Login_WhenPasswordIncorrect_LogsLoginFailedImmediately()
    {
        // Arrange
        var user = User.Create("test_user", "user@hqscare.com", "hashed_CorrectPassword123!", "User");
        await _userRepository.AddAsync(user);
        var command = new LoginCommand("test_user", "WrongPassword!");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(_logger.Entries, Has.Count.EqualTo(1));

            var entry = _logger.Entries[0];
            Assert.That(entry.EventId.Id, Is.EqualTo(9001));
            Assert.That(entry.EventId.Name, Is.EqualTo("LoginFailed"));
            Assert.That(entry.Level, Is.EqualTo(LogLevel.Warning));
            Assert.That(entry.Fields["MaskedIdentifier"], Is.EqualTo("tes***"));
            Assert.That(entry.Fields["ClientIp"], Is.EqualTo("192.168.1.100"));

            // PII protection
            Assert.That(entry.Message, Does.Not.Contain("test_user"));
            Assert.That(entry.Message, Does.Not.Contain("WrongPassword!"));
        });
    }

    [Test]
    public async Task Login_WhenUserNotFound_LogsLoginFailedImmediately()
    {
        // Arrange
        var command = new LoginCommand("nonexistent_user", "Password123!");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(_logger.Entries, Has.Count.EqualTo(1));

            var entry = _logger.Entries[0];
            Assert.That(entry.EventId.Id, Is.EqualTo(9001));
            Assert.That(entry.EventId.Name, Is.EqualTo("LoginFailed"));
            Assert.That(entry.Level, Is.EqualTo(LogLevel.Warning));
            Assert.That(entry.Fields["MaskedIdentifier"], Is.EqualTo("non***"));
            Assert.That(entry.Fields["ClientIp"], Is.EqualTo("192.168.1.100"));

            // PII protection
            Assert.That(entry.Message, Does.Not.Contain("nonexistent_user"));
            Assert.That(entry.Message, Does.Not.Contain("Password123!"));
        });
    }

    [Test]
    public async Task Login_WhenThresholdReached_LogsLoginLockedOutImmediatelyWithLockoutEnd()
    {
        // Arrange
        var user = User.Create("test_user", "user@hqscare.com", "hashed_CorrectPassword123!", "User");
        await _userRepository.AddAsync(user);
        var command = new LoginCommand("test_user", "WrongPassword!");

        // Act: 4 failed attempts
        for (var i = 0; i < 4; i++)
        {
            await _handler.Handle(command, CancellationToken.None);
        }
        Assert.That(_logger.Entries, Has.Count.EqualTo(4));
        Assert.That(_logger.Entries.All(e => e.EventId.Id == 9001), Is.True);

        // 5th attempt reaches lockout
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            // 5th attempt must log exactly ONE event, which is LoginLockedOut (no LoginFailed)
            Assert.That(_logger.Entries, Has.Count.EqualTo(5));
            var entry = _logger.Entries[4];
            Assert.That(entry.EventId.Id, Is.EqualTo(9002));
            Assert.That(entry.EventId.Name, Is.EqualTo("LoginLockedOut"));
            Assert.That(entry.Level, Is.EqualTo(LogLevel.Warning));
            Assert.That(entry.Fields["MaskedIdentifier"], Is.EqualTo("tes***"));
            Assert.That(entry.Fields["ClientIp"], Is.EqualTo("192.168.1.100"));
            Assert.That(entry.Fields.ContainsKey("LockoutEnd"), Is.True);

            // PII protection
            Assert.That(entry.Message, Does.Not.Contain("test_user"));
            Assert.That(entry.Message, Does.Not.Contain("WrongPassword!"));
        });
    }

    [Test]
    public async Task Login_WhenAccountLockedOut_LogsLoginRejectedLockedOutImmediately()
    {
        // Arrange
        _loginAttemptService.LockedUsernames.Add("test_user");
        var command = new LoginCommand("test_user", "AnyPassword!");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(_logger.Entries, Has.Count.EqualTo(1));

            var entry = _logger.Entries[0];
            Assert.That(entry.EventId.Id, Is.EqualTo(9003));
            Assert.That(entry.EventId.Name, Is.EqualTo("LoginRejectedLockedOut"));
            Assert.That(entry.Level, Is.EqualTo(LogLevel.Warning));
            Assert.That(entry.Fields["MaskedIdentifier"], Is.EqualTo("tes***"));
            Assert.That(entry.Fields["ClientIp"], Is.EqualTo("192.168.1.100"));

            // PII protection
            Assert.That(entry.Message, Does.Not.Contain("test_user"));
            Assert.That(entry.Message, Does.Not.Contain("AnyPassword!"));
        });
    }

    [Test]
    public async Task Login_WhenAccountLockedByConcurrentRequest_LogsLoginRejectedLockedOutImmediately()
    {
        // Arrange
        var user = User.Create("test_user", "user@hqscare.com", "hashed_CorrectPassword123!", "User");
        await _userRepository.AddAsync(user);
        _loginAttemptService.LockedByConcurrentRequest = true;
        var command = new LoginCommand("test_user", "WrongPassword!");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(UserErrors.AccountLockedTemporarily(15)));
            Assert.That(_logger.Entries, Has.Count.EqualTo(1));

            var entry = _logger.Entries[0];
            Assert.That(entry.EventId.Id, Is.EqualTo(9003));
            Assert.That(entry.EventId.Name, Is.EqualTo("LoginRejectedLockedOut"));
            Assert.That(entry.Level, Is.EqualTo(LogLevel.Warning));
            Assert.That(entry.Fields["MaskedIdentifier"], Is.EqualTo("tes***"));
            Assert.That(entry.Fields["ClientIp"], Is.EqualTo("192.168.1.100"));

            // PII protection
            Assert.That(entry.Message, Does.Not.Contain("test_user"));
            Assert.That(entry.Message, Does.Not.Contain("WrongPassword!"));
        });
    }

    [Test]
    public async Task Login_WhenAccountInactive_LogsLoginRejectedInactiveImmediately()
    {
        // Arrange
        var user = User.Create("inactive_user", "inactive@hqscare.com", "hashed_Password123!", "Inactive User");
        user.Deactivate(_now);
        await _userRepository.AddAsync(user);

        var command = new LoginCommand("inactive_user", "Password123!");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(_logger.Entries, Has.Count.EqualTo(1));

            var entry = _logger.Entries[0];
            Assert.That(entry.EventId.Id, Is.EqualTo(9004));
            Assert.That(entry.EventId.Name, Is.EqualTo("LoginRejectedInactive"));
            Assert.That(entry.Level, Is.EqualTo(LogLevel.Warning));
            Assert.That(entry.Fields["UserId"], Is.EqualTo(user.Id));
            Assert.That(entry.Fields["ClientIp"], Is.EqualTo("192.168.1.100"));

            // PII protection
            Assert.That(entry.Message, Does.Not.Contain("inactive_user"));
            Assert.That(entry.Message, Does.Not.Contain("Password123!"));
        });
    }

    [Test]
    public async Task Login_WhenLoginSucceeded_EnqueuesLoginSucceededAndLogsAfterCollectorExecution()
    {
        // Arrange
        var user = User.Create("test_user", "user@hqscare.com", "hashed_CorrectPassword123!", "User");
        await _userRepository.AddAsync(user);
        var command = new LoginCommand("test_user", "CorrectPassword123!");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert before save commit: not logged yet
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_logger.Entries, Is.Empty, "LoginSucceeded must NOT log before UoW SaveChanges succeeds.");

        // Simulate UnitOfWorkBehaviour executing the queued actions on save success
        _securityLogCollector.Execute();

        // Assert after save commit
        Assert.Multiple(() =>
        {
            Assert.That(_logger.Entries, Has.Count.EqualTo(1));
            var entry = _logger.Entries[0];
            Assert.That(entry.EventId.Id, Is.EqualTo(9005));
            Assert.That(entry.EventId.Name, Is.EqualTo("LoginSucceeded"));
            Assert.That(entry.Level, Is.EqualTo(LogLevel.Information));
            Assert.That(entry.Fields["UserId"], Is.EqualTo(user.Id));
            Assert.That(entry.Fields["ClientIp"], Is.EqualTo("192.168.1.100"));

            // PII protection
            Assert.That(entry.Message, Does.Not.Contain("test_user"));
            Assert.That(entry.Message, Does.Not.Contain("CorrectPassword123!"));
            Assert.That(entry.Message, Does.Not.Contain(result.Value.AccessToken));
            Assert.That(entry.Message, Does.Not.Contain(result.Value.RefreshToken));
        });
    }

    [Test]
    public async Task Login_WhenSuccessful_GeneratesRefreshTokenAndAccessTokenWithSameSessionId()
    {
        // Arrange
        var user = User.Create("test_user", "user@hqscare.com", "hashed_CorrectPassword123!", "User");
        await _userRepository.AddAsync(user);

        var command = new LoginCommand("test_user", "CorrectPassword123!");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var refreshToken = user.RefreshTokens.Last();
            Assert.That(refreshToken.SessionId, Is.Not.EqualTo(Guid.Empty));
            Assert.That(_jwtTokenGenerator.LastGeneratedSessionId, Is.EqualTo(refreshToken.SessionId));
        });
    }

    #region Password Rehashing Tests

    [Test]
    public async Task Login_WhenPasswordRequiresRehash_RehashesPasswordInDatabaseAndSucceeds()
    {
        // Arrange
        const string oldPasswordHash = "old_legacy_100k_hash";
        var user = User.Create("test_user", "user@hqscare.com", oldPasswordHash, "User");
        await _userRepository.AddAsync(user);

        _passwordHasher.CustomVerification = (hash, password) =>
        {
            if (hash == oldPasswordHash && password == "MyPassword123!")
            {
                return PasswordCheckResult.SuccessRehashNeeded;
            }
            return PasswordCheckResult.Failed;
        };

        var command = new LoginCommand("test_user", "MyPassword123!");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(user.PasswordHash, Is.Not.EqualTo(oldPasswordHash));
            Assert.That(user.PasswordHash, Is.EqualTo(_passwordHasher.HashPassword("MyPassword123!")));
        });
    }

    [Test]
    public async Task Login_WhenPasswordIncorrect_DoesNotRehashPassword()
    {
        // Arrange
        const string oldPasswordHash = "old_legacy_100k_hash";
        var user = User.Create("test_user", "user@hqscare.com", oldPasswordHash, "User");
        await _userRepository.AddAsync(user);

        var command = new LoginCommand("test_user", "WrongPassword!");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(user.PasswordHash, Is.EqualTo(oldPasswordHash));
        });
    }

    [Test]
    public async Task Login_WhenUserDeactivated_DoesNotRehashPassword()
    {
        // Arrange
        const string oldPasswordHash = "old_legacy_100k_hash";
        var user = User.Create("inactive_user", "inactive@hqscare.com", oldPasswordHash, "Inactive User");
        user.Deactivate(_now);
        await _userRepository.AddAsync(user);

        _passwordHasher.CustomVerification = (hash, password) => PasswordCheckResult.SuccessRehashNeeded;

        var command = new LoginCommand("inactive_user", "Password123!");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(UserErrors.AccountLocked));
            Assert.That(user.PasswordHash, Is.EqualTo(oldPasswordHash));
        });
    }

    [Test]
    public async Task Login_WhenUserNotFound_DoesNotRehash()
    {
        // Arrange
        _passwordHasher.CustomVerification = (hash, password) => PasswordCheckResult.SuccessRehashNeeded;
        var command = new LoginCommand("notfound_user", "Password123!");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(UserErrors.InvalidCredentials));
            Assert.That(_userRepository.Users, Is.Empty);
        });
    }

    #endregion

    #endregion
}
