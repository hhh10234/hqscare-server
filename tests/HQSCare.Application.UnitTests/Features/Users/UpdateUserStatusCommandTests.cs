using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Features.Users.Commands.UpdateUserStatus;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Users;

[TestFixture]
public class UpdateUserStatusCommandTests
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

    private UpdateUserStatusCommandHandler CreateHandler(
        ICurrentUser currentUser,
        RecordingLogger<UpdateUserStatusCommandHandler>? logger = null,
        SecurityLogCollector? collector = null,
        FakeClientIpProvider? ipProvider = null)
    {
        var provider = new TestServiceProvider();
        provider.Register<ICurrentUser>(currentUser);
        provider.Register<IUserRepository>(_userRepository);
        provider.Register<TimeProvider>(_timeProvider);
        provider.Register<ITokenRevocationService>(_tokenRevocationService);
        provider.Register<IClientIpProvider>(ipProvider ?? new FakeClientIpProvider("10.0.0.20"));
        provider.Register<ISecurityLogCollector>(collector ?? new SecurityLogCollector());
        provider.Register<ILogger<UpdateUserStatusCommandHandler>>(logger ?? new RecordingLogger<UpdateUserStatusCommandHandler>());
        return TestHandlerFactory.Create<UpdateUserStatusCommandHandler>(provider);
    }

    [Test]
    public async Task Handle_WhenAdminDeactivatesSelf_ReturnsCannotDeactivateSelf()
    {
        // Arrange
        var admin = User.Create("admin_user", "admin@hqscare.com", "hash", "Admin User", role: "CooperativeRepresentative");
        var currentUser = new FakeCurrentUser(admin.Id);
        await _userRepository.AddAsync(admin);

        var handler = CreateHandler(currentUser);
        var command = new UpdateUserStatusCommand(admin.Id, IsActive: false);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(UserErrors.CannotDeactivateSelf));
            Assert.That(admin.IsActive, Is.True);
            Assert.That(_tokenRevocationService.RevocationCutoffs.Count, Is.EqualTo(0),
                "RevokeAllAsync must NOT be called when admin deactivates self.");
        });
    }

    [Test]
    public async Task Handle_WhenAdminActivatesSelf_ReturnsSuccess()
    {
        // Arrange
        var admin = User.Create("admin_user", "admin@hqscare.com", "hash", "Admin User", role: "CooperativeRepresentative");
        var currentUser = new FakeCurrentUser(admin.Id);
        await _userRepository.AddAsync(admin);

        var handler = CreateHandler(currentUser);
        var command = new UpdateUserStatusCommand(admin.Id, IsActive: true);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(admin.IsActive, Is.True);
        });
    }

    [Test]
    public async Task Handle_WhenAdminDeactivatesAnotherUser_ReturnsSuccessAndDeactivatesUser()
    {
        // Arrange
        var admin = User.Create("admin_user", "admin@hqscare.com", "hash", "Admin User", role: "CooperativeRepresentative");
        var otherUser = User.Create("other_user", "other@hqscare.com", "hash", "Other User");
        var currentUser = new FakeCurrentUser(admin.Id);
        await _userRepository.AddAsync(admin);
        await _userRepository.AddAsync(otherUser);

        var handler = CreateHandler(currentUser);
        var command = new UpdateUserStatusCommand(otherUser.Id, IsActive: false);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(otherUser.IsActive, Is.False);
        });
    }

    [Test]
    public async Task Handle_WhenAdminDeactivatesUser_CallsRevokeAllAsyncWithCurrentTime()
    {
        // Arrange
        var admin = User.Create("admin_user", "admin@hqscare.com", "hash", "Admin User", role: "CooperativeRepresentative");
        var otherUser = User.Create("other_user", "other@hqscare.com", "hash", "Other User");
        var currentUser = new FakeCurrentUser(admin.Id);
        await _userRepository.AddAsync(admin);
        await _userRepository.AddAsync(otherUser);

        var handler = CreateHandler(currentUser);
        var command = new UpdateUserStatusCommand(otherUser.Id, IsActive: false);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_tokenRevocationService.RevocationCutoffs.ContainsKey(otherUser.Id), Is.True);
            Assert.That(_tokenRevocationService.RevocationCutoffs[otherUser.Id], Is.EqualTo(_now));
        });
    }

    [Test]
    public async Task Handle_WhenAdminActivatesUser_DoesNotCallRevokeAllAsync()
    {
        // Arrange
        var admin = User.Create("admin_user", "admin@hqscare.com", "hash", "Admin User", role: "CooperativeRepresentative");
        var otherUser = User.Create("other_user", "other@hqscare.com", "hash", "Other User");
        otherUser.Deactivate(_now.AddDays(-1));
        var currentUser = new FakeCurrentUser(admin.Id);
        await _userRepository.AddAsync(admin);
        await _userRepository.AddAsync(otherUser);

        var handler = CreateHandler(currentUser);
        var command = new UpdateUserStatusCommand(otherUser.Id, IsActive: true);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(otherUser.IsActive, Is.True);
            Assert.That(_tokenRevocationService.RevocationCutoffs.ContainsKey(otherUser.Id), Is.False);
        });
    }

    [Test]
    public async Task Handle_WhenUserNotFound_ReturnsNotFoundError()
    {
        // Arrange
        var admin = User.Create("admin_user", "admin@hqscare.com", "hash", "Admin User", role: "CooperativeRepresentative");
        var nonExistentId = Guid.NewGuid();
        var currentUser = new FakeCurrentUser(admin.Id);
        await _userRepository.AddAsync(admin);

        var handler = CreateHandler(currentUser);
        var command = new UpdateUserStatusCommand(nonExistentId, IsActive: false);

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

    #region Security Event Logging Tests

    [Test]
    public async Task Handle_WhenStatusUpdated_EnqueuesUserStatusChangedAndLogsAfterCollectorExecution()
    {
        // Arrange
        var admin = User.Create("admin_user", "admin@hqscare.com", "hash", "Admin User", role: "CooperativeRepresentative");
        var otherUser = User.Create("other_user", "other@hqscare.com", "hash", "Other User");
        var currentUser = new FakeCurrentUser(admin.Id);
        await _userRepository.AddAsync(admin);
        await _userRepository.AddAsync(otherUser);

        var logger = new RecordingLogger<UpdateUserStatusCommandHandler>();
        var collector = new SecurityLogCollector();
        var ipProvider = new FakeClientIpProvider("10.0.0.25");
        var handler = CreateHandler(currentUser, logger, collector, ipProvider);

        var command = new UpdateUserStatusCommand(otherUser.Id, IsActive: false);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert before save: not logged yet
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(logger.Entries, Is.Empty, "UserStatusChanged must NOT log before UoW SaveChanges succeeds.");

        // Simulate UnitOfWorkBehaviour executing queued actions
        collector.Execute();

        // Assert after save
        Assert.Multiple(() =>
        {
            Assert.That(logger.Entries, Has.Count.EqualTo(1));
            var entry = logger.Entries[0];
            Assert.That(entry.EventId.Id, Is.EqualTo(9010));
            Assert.That(entry.EventId.Name, Is.EqualTo("UserStatusChanged"));
            Assert.That(entry.Level, Is.EqualTo(LogLevel.Information));
            Assert.That(entry.Fields["ActorId"], Is.EqualTo(admin.Id));
            Assert.That(entry.Fields["TargetUserId"], Is.EqualTo(otherUser.Id));
            Assert.That(entry.Fields["IsActive"], Is.EqualTo(false));
            Assert.That(entry.Fields["ClientIp"], Is.EqualTo("10.0.0.25"));
        });
    }

    [Test]
    public async Task Handle_WhenAdminDeactivatesSelfOrUserNotFound_DoesNotLogSecurityEvent()
    {
        // Branch 1: CannotDeactivateSelf
        var admin = User.Create("admin_user", "admin@hqscare.com", "hash", "Admin User", role: Roles.CooperativeRepresentative);
        var currentUser = new FakeCurrentUser(admin.Id);
        await _userRepository.AddAsync(admin);

        var logger = new RecordingLogger<UpdateUserStatusCommandHandler>();
        var collector = new SecurityLogCollector();
        var handler = CreateHandler(currentUser, logger, collector);

        var selfCommand = new UpdateUserStatusCommand(admin.Id, IsActive: false);
        var selfResult = await handler.Handle(selfCommand, CancellationToken.None);
        Assert.That(selfResult.IsFailure, Is.True);
        Assert.That(logger.Entries, Is.Empty, "CannotDeactivateSelf must not log security event.");
        collector.Execute();
        Assert.That(logger.Entries, Is.Empty);

        // Branch 2: NotFound
        var nonExistentId = Guid.NewGuid();
        var notFoundCommand = new UpdateUserStatusCommand(nonExistentId, IsActive: false);
        var notFoundResult = await handler.Handle(notFoundCommand, CancellationToken.None);
        Assert.That(notFoundResult.IsFailure, Is.True);
        Assert.That(logger.Entries, Is.Empty, "NotFound must not log security event.");
        collector.Execute();
        Assert.That(logger.Entries, Is.Empty);
    }

    #endregion
}
