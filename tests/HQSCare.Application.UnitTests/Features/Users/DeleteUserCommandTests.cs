using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Features.Users.Commands.DeleteUser;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Users;

[TestFixture]
public class DeleteUserCommandTests
{
    private FakeUserRepository _userRepository;
    private FakeTimeProvider _timeProvider;
    private FakeTokenRevocationService _tokenRevocationService;
    private DateTimeOffset _now;

    [SetUp]
    public void SetUp()
    {
        _now = new DateTimeOffset(2026, 9, 22, 12, 0, 0, TimeSpan.Zero);
        _timeProvider = new FakeTimeProvider(_now);
        _userRepository = new FakeUserRepository();
        _tokenRevocationService = new FakeTokenRevocationService();
    }

    private DeleteUserCommandHandler CreateHandler(
        ICurrentUser currentUser,
        RecordingLogger<DeleteUserCommandHandler>? logger = null,
        SecurityLogCollector? collector = null,
        FakeClientIpProvider? ipProvider = null)
    {
        var provider = new TestServiceProvider();
        provider.Register<ICurrentUser>(currentUser);
        provider.Register<IUserRepository>(_userRepository);
        provider.Register<TimeProvider>(_timeProvider);
        provider.Register<ITokenRevocationService>(_tokenRevocationService);
        provider.Register<IClientIpProvider>(ipProvider ?? new FakeClientIpProvider("10.0.0.30"));
        provider.Register<ISecurityLogCollector>(collector ?? new SecurityLogCollector());
        provider.Register<ILogger<DeleteUserCommandHandler>>(logger ?? new RecordingLogger<DeleteUserCommandHandler>());
        return TestHandlerFactory.Create<DeleteUserCommandHandler>(provider);
    }

    [Test]
    public async Task Handle_WhenAdminDeletesSelf_ReturnsCannotDeleteSelf()
    {
        // Arrange
        var adminId = Guid.NewGuid();
        var currentUser = new FakeCurrentUser(adminId);
        var handler = CreateHandler(currentUser);

        var command = new DeleteUserCommand(adminId);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(UserErrors.CannotDeleteSelf));
            Assert.That(_tokenRevocationService.RevocationCutoffs.Count, Is.EqualTo(0),
                "RevokeAllAsync must NOT be called when admin deletes self.");
        });
    }

    [Test]
    public async Task Handle_WhenUserNotFound_ReturnsNotFoundError()
    {
        // Arrange
        var adminId = Guid.NewGuid();
        var nonExistentId = Guid.NewGuid();
        var currentUser = new FakeCurrentUser(adminId);
        var handler = CreateHandler(currentUser);

        var command = new DeleteUserCommand(nonExistentId);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(UserErrors.NotFound(nonExistentId)));
            Assert.That(_tokenRevocationService.RevocationCutoffs.Count, Is.EqualTo(0),
                "RevokeAllAsync must NOT be called when user is not found.");
        });
    }

    [Test]
    public async Task Handle_WhenValid_SoftDeletesUserAndCallsRevokeAllAsyncWithCurrentTime()
    {
        // Arrange
        var adminId = Guid.NewGuid();
        var targetUser = User.Create("target_user", "target@hqscare.com", "hash", "Target User");
        await _userRepository.AddAsync(targetUser);

        var currentUser = new FakeCurrentUser(adminId);
        var handler = CreateHandler(currentUser);

        var command = new DeleteUserCommand(targetUser.Id);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(targetUser.IsDeleted, Is.True);
            Assert.That(targetUser.DeletedBy, Is.EqualTo(adminId));
            Assert.That(targetUser.IsActive, Is.False);
            Assert.That(_tokenRevocationService.RevocationCutoffs.ContainsKey(targetUser.Id), Is.True);
            Assert.That(_tokenRevocationService.RevocationCutoffs[targetUser.Id], Is.EqualTo(_now));
        });
    }
}
