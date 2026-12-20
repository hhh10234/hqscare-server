using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Security;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Features.Account.Commands.ChangePassword;
using HQSCare.Application.Features.Users.Commands.DeleteUser;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Events;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Account;

[TestFixture]
public class AccountCommandTests
{
    private FakeUserRepository _userRepository;
    private FakePasswordHasher _passwordHasher;
    private FakeChangeHistoryRepository _changeHistoryRepository;
    private FakeTimeProvider _timeProvider;
    private FakeTokenRevocationService _tokenRevocationService;
    private DateTimeOffset _now;

    [SetUp]
    public void SetUp()
    {
        _now = new DateTimeOffset(2026, 9, 22, 12, 0, 0, TimeSpan.Zero);
        _timeProvider = new FakeTimeProvider(_now);
        _userRepository = new FakeUserRepository();
        _passwordHasher = new FakePasswordHasher();
        _changeHistoryRepository = new FakeChangeHistoryRepository();
        _tokenRevocationService = new FakeTokenRevocationService();
    }

    private ChangePasswordCommandHandler CreateChangePasswordHandler(
        ICurrentUser currentUser,
        RecordingLogger<ChangePasswordCommandHandler>? logger = null,
        SecurityLogCollector? collector = null,
        FakeClientIpProvider? ipProvider = null)
    {
        var provider = new TestServiceProvider();
        provider.Register<ICurrentUser>(currentUser);
        provider.Register<IUserRepository>(_userRepository);
        provider.Register<IPasswordHasher>(_passwordHasher);
        provider.Register<IChangeHistoryRepository>(_changeHistoryRepository);
        provider.Register<TimeProvider>(_timeProvider);
        provider.Register<ITokenRevocationService>(_tokenRevocationService);
        provider.Register<IClientIpProvider>(ipProvider ?? new FakeClientIpProvider("10.0.0.10"));
        provider.Register<ISecurityLogCollector>(collector ?? new SecurityLogCollector());
        provider.Register<ILogger<ChangePasswordCommandHandler>>(logger ?? new RecordingLogger<ChangePasswordCommandHandler>());
        return TestHandlerFactory.Create<ChangePasswordCommandHandler>(provider);
    }

    private DeleteUserCommandHandler CreateDeleteUserHandler(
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
        provider.Register<IClientIpProvider>(ipProvider ?? new FakeClientIpProvider("10.0.0.10"));
        provider.Register<ISecurityLogCollector>(collector ?? new SecurityLogCollector());
        provider.Register<ILogger<DeleteUserCommandHandler>>(logger ?? new RecordingLogger<DeleteUserCommandHandler>());
        return TestHandlerFactory.Create<DeleteUserCommandHandler>(provider);
    }

    [Test]
    public async Task ChangePassword_WhenCurrentPasswordInvalid_ReturnsInvalidCurrentPassword()
    {
        // Arrange
        var user = User.Create("user", "user@hqscare.com", "hashed_Current123!", "User");
        await _userRepository.AddAsync(user);

        var currentUser = new FakeCurrentUser(user.Id);
        var handler = CreateChangePasswordHandler(currentUser);

        var command = new ChangePasswordCommand("WrongCurrentPassword!", "NewPassword123!");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(UserErrors.InvalidCurrentPassword));
            Assert.That(_tokenRevocationService.RevocationCutoffs.Count, Is.EqualTo(0),
                "RevokeAllAsync must NOT be called when current password is invalid.");
        });
    }

    [Test]
    public async Task ChangePassword_WhenUserNotFound_ReturnsNotFoundErrorAndDoesNotRevoke()
    {
        // Arrange
        var nonExistentId = Guid.NewGuid();
        var currentUser = new FakeCurrentUser(nonExistentId);
        var handler = CreateChangePasswordHandler(currentUser);

        var command = new ChangePasswordCommand("Current123!", "NewPassword123!");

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
    public async Task ChangePassword_WhenValid_UpdatesPasswordAndReturnsSuccess()
    {
        // Arrange
        var user = User.Create("user", "user@hqscare.com", "hashed_Current123!", "User");
        var activeToken = RefreshToken.Create(user.Id, "token_hash", _now.AddDays(7), _now, sessionId: Guid.NewGuid());
        user.AddRefreshToken(activeToken);
        await _userRepository.AddAsync(user);

        var currentUser = new FakeCurrentUser(user.Id);
        var handler = CreateChangePasswordHandler(currentUser);

        var command = new ChangePasswordCommand("Current123!", "NewPassword123!");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(user.PasswordHash, Is.EqualTo("hashed_NewPassword123!"));
            Assert.That(activeToken.IsRevoked, Is.True); // Revoked all existing sessions
            Assert.That(user.DomainEvents, Has.Count.EqualTo(1));
            Assert.That(user.DomainEvents[0], Is.TypeOf<UserPasswordChangedDomainEvent>());
        });
    }

    [Test]
    public async Task ChangePassword_WhenSuccessful_CallsRevokeAllAsyncWithCurrentTime()
    {
        // Arrange
        var user = User.Create("user", "user@hqscare.com", "hashed_Current123!", "User");
        await _userRepository.AddAsync(user);

        var currentUser = new FakeCurrentUser(user.Id);
        var handler = CreateChangePasswordHandler(currentUser);

        var command = new ChangePasswordCommand("Current123!", "NewPassword123!");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_tokenRevocationService.RevocationCutoffs.ContainsKey(user.Id), Is.True);
            Assert.That(_tokenRevocationService.RevocationCutoffs[user.Id], Is.EqualTo(_now));
        });
    }

    [Test]
    public async Task ChangePassword_WhenCurrentPasswordRequiresRehash_ConsidersPasswordValidAndUpdatesPassword()
    {
        // Arrange
        const string oldHash = "old_legacy_100k_hash";
        var user = User.Create("user", "user@hqscare.com", oldHash, "User");
        await _userRepository.AddAsync(user);

        _passwordHasher.CustomVerification = (hash, password) =>
        {
            if (hash == oldHash && password == "Current123!")
            {
                return PasswordCheckResult.SuccessRehashNeeded;
            }
            return PasswordCheckResult.Failed;
        };

        var currentUser = new FakeCurrentUser(user.Id);
        var handler = CreateChangePasswordHandler(currentUser);

        var command = new ChangePasswordCommand("Current123!", "NewPassword123!");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(user.PasswordHash, Is.EqualTo("hashed_NewPassword123!"));
            Assert.That(_tokenRevocationService.RevocationCutoffs.ContainsKey(user.Id), Is.True);
        });
    }

    [Test]
    public async Task DeleteUser_WhenAdminDeletesSelf_ReturnsCannotDeleteSelf()
    {
        // Arrange
        var adminId = Guid.NewGuid();
        var currentUser = new FakeCurrentUser(adminId);
        var handler = CreateDeleteUserHandler(currentUser);

        var command = new DeleteUserCommand(adminId);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(UserErrors.CannotDeleteSelf));
        });
    }

    [Test]
    public async Task DeleteUser_WhenValid_SoftDeletesUser()
    {
        // Arrange
        var adminId = Guid.NewGuid();
        var targetUser = User.Create("target_user", "target@hqscare.com", "hash", "Target User");
        await _userRepository.AddAsync(targetUser);

        var currentUser = new FakeCurrentUser(adminId);
        var handler = CreateDeleteUserHandler(currentUser);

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
        });
    }

    #region Security Event Logging Tests

    [Test]
    public async Task ChangePassword_WhenCurrentPasswordInvalid_LogsPasswordChangeRejectedImmediately()
    {
        // Arrange
        var user = User.Create("user", "user@hqscare.com", "hashed_Current123!", "User");
        await _userRepository.AddAsync(user);

        var currentUser = new FakeCurrentUser(user.Id);
        var logger = new RecordingLogger<ChangePasswordCommandHandler>();
        var ipProvider = new FakeClientIpProvider("10.0.0.12");
        var handler = CreateChangePasswordHandler(currentUser, logger, ipProvider: ipProvider);

        var command = new ChangePasswordCommand("WrongCurrentPassword!", "NewPassword123!");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(logger.Entries, Has.Count.EqualTo(1));

            var entry = logger.Entries[0];
            Assert.That(entry.EventId.Id, Is.EqualTo(9009));
            Assert.That(entry.EventId.Name, Is.EqualTo("PasswordChangeRejected"));
            Assert.That(entry.Level, Is.EqualTo(LogLevel.Warning));
            Assert.That(entry.Fields["UserId"], Is.EqualTo(user.Id));
            Assert.That(entry.Fields["ClientIp"], Is.EqualTo("10.0.0.12"));

            // PII protection: never log plain passwords
            Assert.That(entry.Message, Does.Not.Contain("WrongCurrentPassword!"));
            Assert.That(entry.Message, Does.Not.Contain("NewPassword123!"));
        });
    }

    [Test]
    public async Task ChangePassword_WhenValid_EnqueuesPasswordChangedAndLogsAfterCollectorExecution()
    {
        // Arrange
        var user = User.Create("user", "user@hqscare.com", "hashed_Current123!", "User");
        await _userRepository.AddAsync(user);

        var currentUser = new FakeCurrentUser(user.Id);
        var logger = new RecordingLogger<ChangePasswordCommandHandler>();
        var collector = new SecurityLogCollector();
        var ipProvider = new FakeClientIpProvider("10.0.0.12");
        var handler = CreateChangePasswordHandler(currentUser, logger, collector, ipProvider);

        var command = new ChangePasswordCommand("Current123!", "NewPassword123!");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert before save: not logged yet
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(logger.Entries, Is.Empty, "PasswordChanged must NOT log before UoW SaveChanges succeeds.");

        // Simulate UnitOfWorkBehaviour executing queued actions
        collector.Execute();

        // Assert after save
        Assert.Multiple(() =>
        {
            Assert.That(logger.Entries, Has.Count.EqualTo(1));
            var entry = logger.Entries[0];
            Assert.That(entry.EventId.Id, Is.EqualTo(9008));
            Assert.That(entry.EventId.Name, Is.EqualTo("PasswordChanged"));
            Assert.That(entry.Level, Is.EqualTo(LogLevel.Information));
            Assert.That(entry.Fields["UserId"], Is.EqualTo(user.Id));
            Assert.That(entry.Fields["ClientIp"], Is.EqualTo("10.0.0.12"));

            // PII protection
            Assert.That(entry.Message, Does.Not.Contain("Current123!"));
            Assert.That(entry.Message, Does.Not.Contain("NewPassword123!"));
        });
    }

    [Test]
    public async Task ChangePassword_WhenUserNotFound_DoesNotLogSecurityEvent()
    {
        // Arrange
        var nonExistentId = Guid.NewGuid();
        var currentUser = new FakeCurrentUser(nonExistentId);
        var logger = new RecordingLogger<ChangePasswordCommandHandler>();
        var collector = new SecurityLogCollector();
        var handler = CreateChangePasswordHandler(currentUser, logger, collector);

        var command = new ChangePasswordCommand("Current123!", "NewPassword123!");

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.That(result.IsFailure, Is.True);
        Assert.That(logger.Entries, Is.Empty, "UserNotFound must not log security event.");
        collector.Execute();
        Assert.That(logger.Entries, Is.Empty);
    }

    [Test]
    public async Task DeleteUser_WhenValid_EnqueuesUserDeletedAndLogsAfterCollectorExecution()
    {
        // Arrange
        var adminId = Guid.NewGuid();
        var targetUser = User.Create("target_user", "target@hqscare.com", "hash", "Target User");
        await _userRepository.AddAsync(targetUser);

        var currentUser = new FakeCurrentUser(adminId);
        var logger = new RecordingLogger<DeleteUserCommandHandler>();
        var collector = new SecurityLogCollector();
        var ipProvider = new FakeClientIpProvider("10.0.0.15");
        var handler = CreateDeleteUserHandler(currentUser, logger, collector, ipProvider);

        var command = new DeleteUserCommand(targetUser.Id);

        // Act
        var result = await handler.Handle(command, CancellationToken.None);

        // Assert before save: not logged yet
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(logger.Entries, Is.Empty, "UserDeleted must NOT log before UoW SaveChanges succeeds.");

        // Simulate UnitOfWorkBehaviour executing queued actions
        collector.Execute();

        // Assert after save
        Assert.Multiple(() =>
        {
            Assert.That(logger.Entries, Has.Count.EqualTo(1));
            var entry = logger.Entries[0];
            Assert.That(entry.EventId.Id, Is.EqualTo(9011));
            Assert.That(entry.EventId.Name, Is.EqualTo("UserDeleted"));
            Assert.That(entry.Level, Is.EqualTo(LogLevel.Information));
            Assert.That(entry.Fields["ActorId"], Is.EqualTo(adminId));
            Assert.That(entry.Fields["TargetUserId"], Is.EqualTo(targetUser.Id));
            Assert.That(entry.Fields["ClientIp"], Is.EqualTo("10.0.0.15"));
        });
    }

    [Test]
    public async Task DeleteUser_WhenAdminDeletesSelfOrUserNotFound_DoesNotLogSecurityEvent()
    {
        // Branch 1: CannotDeleteSelf
        var adminId = Guid.NewGuid();
        var currentUser = new FakeCurrentUser(adminId);
        var logger = new RecordingLogger<DeleteUserCommandHandler>();
        var collector = new SecurityLogCollector();
        var handler = CreateDeleteUserHandler(currentUser, logger, collector);

        var selfCommand = new DeleteUserCommand(adminId);
        var selfResult = await handler.Handle(selfCommand, CancellationToken.None);
        Assert.That(selfResult.IsFailure, Is.True);
        Assert.That(logger.Entries, Is.Empty, "CannotDeleteSelf must not log security event.");
        collector.Execute();
        Assert.That(logger.Entries, Is.Empty);

        // Branch 2: NotFound
        var nonExistentId = Guid.NewGuid();
        var notFoundCommand = new DeleteUserCommand(nonExistentId);
        var notFoundResult = await handler.Handle(notFoundCommand, CancellationToken.None);
        Assert.That(notFoundResult.IsFailure, Is.True);
        Assert.That(logger.Entries, Is.Empty, "NotFound must not log security event.");
        collector.Execute();
        Assert.That(logger.Entries, Is.Empty);
    }

    #endregion
}
