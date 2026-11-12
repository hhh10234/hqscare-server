using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Auth.Commands.RefreshToken;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Auth;

[TestFixture]
public class RefreshTokenCommandTests
{
    private FakeUserRepository _userRepository;
    private FakeJwtTokenGenerator _jwtTokenGenerator;
    private FakeTimeProvider _timeProvider;
    private FakeTokenRevocationService _tokenRevocationService;
    private FakePasswordChangeGateService _passwordChangeGateService;
    private FakeClientIpProvider _clientIpProvider;
    private RecordingLogger<RefreshTokenCommandHandler> _logger;
    private TestServiceProvider _serviceProvider;
    private RefreshTokenCommandHandler _handler;
    private DateTimeOffset _now;

    [SetUp]
    public void SetUp()
    {
        _now = new DateTimeOffset(2026, 9, 22, 12, 0, 0, TimeSpan.Zero);
        _timeProvider = new FakeTimeProvider(_now);
        _userRepository = new FakeUserRepository();
        _jwtTokenGenerator = new FakeJwtTokenGenerator();
        _tokenRevocationService = new FakeTokenRevocationService();
        _passwordChangeGateService = new FakePasswordChangeGateService();
        _clientIpProvider = new FakeClientIpProvider("10.0.0.5");
        _logger = new RecordingLogger<RefreshTokenCommandHandler>();

        _serviceProvider = new TestServiceProvider();
        _serviceProvider.Register<IUserRepository>(_userRepository);
        _serviceProvider.Register<IJwtTokenGenerator>(_jwtTokenGenerator);
        _serviceProvider.Register<TimeProvider>(_timeProvider);
        _serviceProvider.Register<ITokenRevocationService>(_tokenRevocationService);
        _serviceProvider.Register<IPasswordChangeGateService>(_passwordChangeGateService);
        _serviceProvider.Register<IClientIpProvider>(_clientIpProvider);
        _serviceProvider.Register<ILogger<RefreshTokenCommandHandler>>(_logger);

        _handler = TestHandlerFactory.Create<RefreshTokenCommandHandler>(_serviceProvider);
    }

    [Test]
    public async Task RefreshToken_WhenTokenRevoked_DetectsReuseRevokesAllTokensAndReturnsRefreshTokenReused()
    {
        // Arrange
        var user = User.Create("test_user", "user@hqscare.com", "hash", "User");
        var rawToken = "stolen_token";
        var tokenHash = _jwtTokenGenerator.HashRefreshToken(rawToken);

        var revokedToken = RefreshToken.Create(user.Id, tokenHash, _now.AddDays(7), _now, sessionId: Guid.NewGuid());
        revokedToken.Revoke(_now);
        user.AddRefreshToken(revokedToken);

        var activeToken = RefreshToken.Create(user.Id, "active_hash", _now.AddDays(7), _now, sessionId: Guid.NewGuid());
        user.AddRefreshToken(activeToken);

        await _userRepository.AddAsync(user);

        var command = new RefreshTokenCommand(rawToken);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        await Assert.MultipleAsync(async () =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(AuthErrors.RefreshTokenReused));
            Assert.That(await _tokenRevocationService.IsRevokedAsync(user.Id, activeToken.CreatedAt), Is.True);
        });
    }

    [Test]
    public async Task RefreshToken_WhenTokenValid_RotatesTokensAndReturnsNewTokens()
    {
        // Arrange
        var user = User.Create("test_user", "user@hqscare.com", "hash", "User");
        var rawToken = "valid_token";
        var tokenHash = _jwtTokenGenerator.HashRefreshToken(rawToken);

        var validToken = RefreshToken.Create(user.Id, tokenHash, _now.AddDays(7), _now, sessionId: Guid.NewGuid());
        user.AddRefreshToken(validToken);
        await _userRepository.AddAsync(user);

        var command = new RefreshTokenCommand(rawToken);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(validToken.IsRevoked, Is.True); // Old token is rotated/revoked
            Assert.That(user.RefreshTokens, Has.Count.EqualTo(2)); // New token added
            Assert.That(result.Value.AccessToken, Is.Not.Empty);
            Assert.That(result.Value.RefreshToken, Is.Not.EqualTo(rawToken));
        });
    }

    [Test]
    public async Task RefreshToken_WhenUserHasExpiredTokens_CleansUpExpiredTokensAndKeepsNonExpiredTokens()
    {
        // Arrange
        var user = User.Create("test_user", "user@hqscare.com", "hash", "User");
        var rawToken = "active_token";
        var tokenHash = _jwtTokenGenerator.HashRefreshToken(rawToken);

        var activeToken = RefreshToken.Create(user.Id, tokenHash, _now.AddDays(7), _now, sessionId: Guid.NewGuid());
        var expiredToken = RefreshToken.Create(user.Id, "expired_hash", _now.AddDays(-1), _now.AddDays(-8), sessionId: Guid.NewGuid());
        var revokedNonExpiredToken = RefreshToken.Create(user.Id, "revoked_hash", _now.AddDays(3), _now.AddDays(-4), sessionId: Guid.NewGuid());
        revokedNonExpiredToken.Revoke(_now.AddDays(-1));

        user.AddRefreshToken(activeToken);
        user.AddRefreshToken(expiredToken);
        user.AddRefreshToken(revokedNonExpiredToken);

        await _userRepository.AddAsync(user);

        var command = new RefreshTokenCommand(rawToken);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            // Expired token was removed; activeToken was rotated (revoked); revokedNonExpiredToken was kept; new token was added
            // Total = activeToken (now revoked) + revokedNonExpiredToken + newToken = 3
            Assert.That(user.RefreshTokens, Has.Count.EqualTo(3));
            Assert.That(user.RefreshTokens.Any(t => t.TokenHash == "expired_hash"), Is.False);
            Assert.That(user.RefreshTokens.Any(t => t.TokenHash == "revoked_hash"), Is.True);
            Assert.That(user.RefreshTokens.Any(t => t.TokenHash == tokenHash && t.IsRevoked), Is.True);
        });
    }

    #region Security Event Logging Tests

    [Test]
    public async Task RefreshToken_WhenTokenRevoked_LogsRefreshTokenReusedImmediately()
    {
        // Arrange
        var user = User.Create("test_user", "user@hqscare.com", "hash", "User");
        var rawToken = "stolen_token";
        var tokenHash = _jwtTokenGenerator.HashRefreshToken(rawToken);

        var revokedToken = RefreshToken.Create(user.Id, tokenHash, _now.AddDays(7), _now, sessionId: Guid.NewGuid());
        revokedToken.Revoke(_now);
        user.AddRefreshToken(revokedToken);
        await _userRepository.AddAsync(user);

        var command = new RefreshTokenCommand(rawToken);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(_logger.Entries, Has.Count.EqualTo(1));

            var entry = _logger.Entries[0];
            Assert.That(entry.EventId.Id, Is.EqualTo(9006));
            Assert.That(entry.EventId.Name, Is.EqualTo("RefreshTokenReused"));
            Assert.That(entry.Level, Is.EqualTo(LogLevel.Warning));
            Assert.That(entry.Fields["UserId"], Is.EqualTo(user.Id));
            Assert.That(entry.Fields["ClientIp"], Is.EqualTo("10.0.0.5"));

            // PII protection: never log raw token or token hash
            Assert.That(entry.Message, Does.Not.Contain(rawToken));
            Assert.That(entry.Message, Does.Not.Contain(tokenHash));
        });
    }

    [Test]
    public async Task RefreshToken_WhenTokenValidOrExpiredOrNotFound_DoesNotLogSecurityEvent()
    {
        // Branch 1: User not found
        var commandNotFound = new RefreshTokenCommand("not_found_token");
        await _handler.Handle(commandNotFound, CancellationToken.None);
        Assert.That(_logger.Entries, Is.Empty, "Token not found must not log security event.");

        // Branch 2: Token valid
        var user = User.Create("valid_user", "valid@hqscare.com", "hash", "User");
        var rawToken = "valid_token";
        var tokenHash = _jwtTokenGenerator.HashRefreshToken(rawToken);
        var validToken = RefreshToken.Create(user.Id, tokenHash, _now.AddDays(7), _now, sessionId: Guid.NewGuid());
        user.AddRefreshToken(validToken);
        await _userRepository.AddAsync(user);

        var commandValid = new RefreshTokenCommand(rawToken);
        await _handler.Handle(commandValid, CancellationToken.None);
        Assert.That(_logger.Entries, Is.Empty, "Normal token refresh must not log security event.");
    }

    [Test]
    public async Task RefreshToken_WhenTokenRevokedInDbAndSessionRevoked_DetectsReuseRevokesAllTokensAndReturnsRefreshTokenReused()
    {
        // Arrange: (a) token already revoked in DB AND session revoked in Redis -> reuse detection runs first
        var user = User.Create("test_user", "user@hqscare.com", "hash", "User");
        var rawToken = "stolen_token";
        var tokenHash = _jwtTokenGenerator.HashRefreshToken(rawToken);
        var sessionId = Guid.NewGuid();

        var revokedToken = RefreshToken.Create(user.Id, tokenHash, _now.AddDays(7), _now, sessionId: sessionId);
        revokedToken.Revoke(_now);
        user.AddRefreshToken(revokedToken);
        await _userRepository.AddAsync(user);

        await _tokenRevocationService.RevokeSessionAsync(user.Id, sessionId, _now);

        var command = new RefreshTokenCommand(rawToken);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(AuthErrors.RefreshTokenReused));
            Assert.That(_tokenRevocationService.RevocationCutoffs.ContainsKey(user.Id), Is.True);
        });
    }

    [Test]
    public async Task RefreshToken_WhenTokenNotRevokedInDbAndSessionRevoked_ReturnsInvalidRefreshTokenWithoutRevokingAll()
    {
        // Arrange: (b) token active in DB, but session revoked in Redis -> rejected without revoking whole family
        var user = User.Create("test_user", "user@hqscare.com", "hash", "User");
        var rawToken = "session_revoked_token";
        var tokenHash = _jwtTokenGenerator.HashRefreshToken(rawToken);
        var sessionId = Guid.NewGuid();

        var activeToken = RefreshToken.Create(user.Id, tokenHash, _now.AddDays(7), _now, sessionId: sessionId);
        user.AddRefreshToken(activeToken);
        await _userRepository.AddAsync(user);

        await _tokenRevocationService.RevokeSessionAsync(user.Id, sessionId, _now);

        var command = new RefreshTokenCommand(rawToken);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(AuthErrors.InvalidRefreshToken));
            Assert.That(_tokenRevocationService.RevocationCutoffs.ContainsKey(user.Id), Is.False, "Must NOT call RevokeAllAsync when session is revoked");
        });
    }

    [Test]
    public async Task RefreshToken_WhenSuccessful_PreservesSessionIdFromOldTokenForNewRefreshTokenAndAccessToken()
    {
        // Arrange: (c) token rotation preserves old sessionId
        var user = User.Create("test_user", "user@hqscare.com", "hash", "User");
        var rawToken = "active_token";
        var tokenHash = _jwtTokenGenerator.HashRefreshToken(rawToken);
        var expectedSessionId = Guid.NewGuid();

        var currentToken = RefreshToken.Create(user.Id, tokenHash, _now.AddDays(7), _now, sessionId: expectedSessionId);
        user.AddRefreshToken(currentToken);
        await _userRepository.AddAsync(user);

        var command = new RefreshTokenCommand(rawToken);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            var newRefreshToken = user.RefreshTokens.First(t => !t.IsRevoked);
            Assert.That(newRefreshToken.SessionId, Is.EqualTo(expectedSessionId));
            Assert.That(_jwtTokenGenerator.LastGeneratedSessionId, Is.EqualTo(expectedSessionId));
        });
    }

    [Test]
    public async Task RefreshToken_WhenGateActive_ReturnsMustChangePasswordTrue()
    {
        // Arrange
        var user = User.Create("gate_user", "gate@hqscare.com", "hash", "OrchardOwner");
        var rawToken = "active_token";
        var tokenHash = _jwtTokenGenerator.HashRefreshToken(rawToken);

        var currentToken = RefreshToken.Create(user.Id, tokenHash, _now.AddDays(7), _now, sessionId: Guid.NewGuid());
        user.AddRefreshToken(currentToken);
        await _userRepository.AddAsync(user);

        await _passwordChangeGateService.SetMustChangePasswordAsync(user.Id);

        var command = new RefreshTokenCommand(rawToken);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.MustChangePassword, Is.True);
        });
    }

    [Test]
    public async Task RefreshToken_WhenGateInactive_ReturnsMustChangePasswordFalse()
    {
        // Arrange
        var user = User.Create("normal_user", "normal@hqscare.com", "hash", "OrchardOwner");
        var rawToken = "active_token";
        var tokenHash = _jwtTokenGenerator.HashRefreshToken(rawToken);

        var currentToken = RefreshToken.Create(user.Id, tokenHash, _now.AddDays(7), _now, sessionId: Guid.NewGuid());
        user.AddRefreshToken(currentToken);
        await _userRepository.AddAsync(user);

        var command = new RefreshTokenCommand(rawToken);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.MustChangePassword, Is.False);
        });
    }

    #endregion
}
