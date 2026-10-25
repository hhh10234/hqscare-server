using HQSCare.Application.Features.Auth.Commands.Logout;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Auth;

[TestFixture]
public class LogoutCommandTests
{
    private FakeUserRepository _userRepository;
    private FakeJwtTokenGenerator _jwtTokenGenerator;
    private FakeTimeProvider _timeProvider;
    private FakeTokenRevocationService _tokenRevocationService;
    private DateTimeOffset _now;

    [SetUp]
    public void SetUp()
    {
        _now = new DateTimeOffset(2026, 9, 22, 12, 0, 0, TimeSpan.Zero);
        _timeProvider = new FakeTimeProvider(_now);
        _userRepository = new FakeUserRepository();
        _jwtTokenGenerator = new FakeJwtTokenGenerator();
        _tokenRevocationService = new FakeTokenRevocationService();
    }

    [Test]
    public async Task Handle_WhenTokenBelongsToCurrentUser_RevokesTokenAndSessionAndReturnsSuccess()
    {
        // Arrange
        var user = User.Create("user", "user@hqscare.com", "hash", "User");
        var rawToken = "user_refresh_token";
        var tokenHash = _jwtTokenGenerator.HashRefreshToken(rawToken);

        var token = RefreshToken.Create(user.Id, tokenHash, _now.AddDays(7), _now, sessionId: Guid.NewGuid());
        user.AddRefreshToken(token);
        await _userRepository.AddAsync(user);

        var callingSessionId = Guid.NewGuid();
        var currentUser = new FakeCurrentUser(user.Id, sessionId: callingSessionId);
        var handler = new LogoutCommandHandler(currentUser, _userRepository, _jwtTokenGenerator, _timeProvider, _tokenRevocationService);

        // Act
        var result = await handler.Handle(new LogoutCommand(rawToken), CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(token.IsRevoked, Is.True);
            Assert.That(token.RevokedAt, Is.EqualTo(_now));
            Assert.That(_tokenRevocationService.RevokedSessions.ContainsKey((user.Id, callingSessionId)), Is.True);
            Assert.That(_tokenRevocationService.RevokedSessions[(user.Id, callingSessionId)], Is.EqualTo(_now));
        });
    }

    [Test]
    public async Task Handle_WhenTokenBelongsToAnotherUser_RevokesCallingUserSessionAndDoesNotRevokeOtherUserToken()
    {
        // Arrange
        var userA = User.Create("user_a", "userA@hqscare.com", "hash", "User A");
        var userB = User.Create("user_b", "userB@hqscare.com", "hash", "User B");

        var rawTokenB = "user_b_refresh_token";
        var tokenHashB = _jwtTokenGenerator.HashRefreshToken(rawTokenB);

        var tokenB = RefreshToken.Create(userB.Id, tokenHashB, _now.AddDays(7), _now, sessionId: Guid.NewGuid());
        userB.AddRefreshToken(tokenB);

        await _userRepository.AddAsync(userA);
        await _userRepository.AddAsync(userB);

        var callingSessionIdA = Guid.NewGuid();
        var currentUserA = new FakeCurrentUser(userA.Id, sessionId: callingSessionIdA);
        var handler = new LogoutCommandHandler(currentUserA, _userRepository, _jwtTokenGenerator, _timeProvider, _tokenRevocationService);

        // Act: User A attempts to logout using User B's token
        var result = await handler.Handle(new LogoutCommand(rawTokenB), CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(tokenB.IsRevoked, Is.False);
            Assert.That(tokenB.RevokedAt, Is.Null);
            Assert.That(_tokenRevocationService.RevokedSessions.ContainsKey((userA.Id, callingSessionIdA)), Is.True);
            Assert.That(_tokenRevocationService.RevokedSessions[(userA.Id, callingSessionIdA)], Is.EqualTo(_now));
        });
    }

    [Test]
    public async Task Handle_WhenTokenDoesNotExist_RevokesCallingUserSessionAndReturnsSuccess()
    {
        // Arrange
        var user = User.Create("user", "user@hqscare.com", "hash", "User");
        await _userRepository.AddAsync(user);

        var callingSessionId = Guid.NewGuid();
        var currentUser = new FakeCurrentUser(user.Id, sessionId: callingSessionId);
        var handler = new LogoutCommandHandler(currentUser, _userRepository, _jwtTokenGenerator, _timeProvider, _tokenRevocationService);

        // Act
        var result = await handler.Handle(new LogoutCommand("non_existent_token"), CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_tokenRevocationService.RevokedSessions.ContainsKey((user.Id, callingSessionId)), Is.True);
            Assert.That(_tokenRevocationService.RevokedSessions[(user.Id, callingSessionId)], Is.EqualTo(_now));
        });
    }
}
