using System.Text.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Users.Commands.UpdateOrchardOwner;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Users;

[TestFixture]
public class UpdateOrchardOwnerCommandTests
{
    private FakeUserRepository _userRepository = null!;
    private FakeChangeHistoryRepository _changeHistoryRepository = null!;
    private FakeCurrentUser _currentUser = null!;
    private FakeTimeProvider _timeProvider = null!;
    private TestServiceProvider _serviceProvider = null!;
    private UpdateOrchardOwnerCommandHandler _handler = null!;

    [SetUp]
    public void SetUp()
    {
        _userRepository = new FakeUserRepository();
        _changeHistoryRepository = new FakeChangeHistoryRepository();
        _currentUser = new FakeCurrentUser(Guid.NewGuid());
        _timeProvider = new FakeTimeProvider(new DateTimeOffset(2026, 10, 31, 10, 0, 0, TimeSpan.Zero));

        _serviceProvider = new TestServiceProvider();
        _serviceProvider.Register<IUserRepository>(_userRepository);
        _serviceProvider.Register<IChangeHistoryRepository>(_changeHistoryRepository);
        _serviceProvider.Register<ICurrentUser>(_currentUser);
        _serviceProvider.Register<TimeProvider>(_timeProvider);

        _handler = TestHandlerFactory.Create<UpdateOrchardOwnerCommandHandler>(_serviceProvider);
    }

    [Test]
    public async Task Handle_WhenUserNotFound_ReturnsNotFound()
    {
        var targetId = Guid.NewGuid();
        var command = new UpdateOrchardOwnerCommand(targetId, "New Name", "0901234567", "owner@example.com", [1, 2, 3, 4]);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(UserErrors.NotFound(targetId).Code));
    }

    [Test]
    public async Task Handle_WhenUserIsNotOrchardOwner_ReturnsCannotModifyNonOrchardOwner()
    {
        var admin = User.Create("admin", "admin@hqscare.com", "hash", "Admin User", role: Roles.CooperativeRepresentative);
        await _userRepository.AddAsync(admin);

        var command = new UpdateOrchardOwnerCommand(admin.Id, "New Name", "0901234567", admin.Email, admin.RowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(UserErrors.CannotModifyNonOrchardOwner));
    }

    [Test]
    public async Task Handle_WhenRowVersionMismatch_ReturnsConcurrencyConflict()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", phoneNumber: "0901111111", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        var staleRowVersion = new byte[] { 255, 255, 255, 255 };
        var command = new UpdateOrchardOwnerCommand(
            owner.Id,
            "Updated Full Name",
            "0909999999",
            owner.Email,
            staleRowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
        });
    }

    [Test]
    public async Task Handle_WhenRowVersionMismatch_EvenIfNoOp_ReturnsConcurrencyConflict()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", phoneNumber: "0901111111", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        var staleRowVersion = new byte[] { 255, 255, 255, 255 };
        // Same fullName and phoneNumber as current user (no-op values) but stale RowVersion
        var command = new UpdateOrchardOwnerCommand(
            owner.Id,
            owner.FullName,
            owner.PhoneNumber!,
            owner.Email,
            staleRowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
            Assert.That(_changeHistoryRepository.ChangeHistories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenPhoneNumberAlreadyExistsForAnotherUser_ReturnsConflict()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", phoneNumber: "0901111111", role: Roles.OrchardOwner);
        var other = User.Create("owner2", "owner2@hqscare.com", "hash", "Owner Two", phoneNumber: "0902222222", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);
        await _userRepository.AddAsync(other);

        var command = new UpdateOrchardOwnerCommand(owner.Id, "Owner One", "0902222222", owner.Email, owner.RowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(UserErrors.PhoneNumberAlreadyExists));
    }

    [Test]
    public async Task Handle_WhenPhoneNumberMatchesCurrentUsersPhone_SucceedsWithoutConflict()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", phoneNumber: "0901111111", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        var command = new UpdateOrchardOwnerCommand(owner.Id, "Owner One Renamed", "0901111111", owner.Email, owner.RowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(owner.FullName, Is.EqualTo("Owner One Renamed"));
            Assert.That(owner.PhoneNumber, Is.EqualTo("0901111111"));
            Assert.That(_changeHistoryRepository.ChangeHistories, Has.Count.EqualTo(1));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].ChangedFields, Is.EqualTo("FullName"));
        });
    }

    [Test]
    public async Task Handle_WhenValidNoOp_ReturnsSuccessAndDoesNotAddChangeHistory()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", phoneNumber: "0901111111", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        var command = new UpdateOrchardOwnerCommand(owner.Id, "Owner One", "0901111111", owner.Email, owner.RowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_changeHistoryRepository.ChangeHistories, Is.Empty);
            Assert.That(_userRepository.ExistsByPhoneNumberCallCount, Is.EqualTo(0),
                "No-op updates must not query phone number existence.");
        });
    }

    [Test]
    public async Task Handle_WhenOnlyFullNameChanged_DoesNotQueryPhoneNumberExistence()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", phoneNumber: "0901111111", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        _userRepository.ExistsByPhoneNumberCallCount = 0;
        var command = new UpdateOrchardOwnerCommand(owner.Id, "Owner One Renamed", "0901111111", owner.Email, owner.RowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(owner.FullName, Is.EqualTo("Owner One Renamed"));
            Assert.That(_userRepository.ExistsByPhoneNumberCallCount, Is.EqualTo(0),
                "When phone number is unchanged, ExistsByPhoneNumberAsync must not be called.");
        });
    }

    [Test]
    public async Task Handle_WhenPhoneNumberChanged_QueriesPhoneNumberExistence()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", phoneNumber: "0901111111", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        _userRepository.ExistsByPhoneNumberCallCount = 0;
        var command = new UpdateOrchardOwnerCommand(owner.Id, "Owner One", "0909999999", owner.Email, owner.RowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(owner.PhoneNumber, Is.EqualTo("0909999999"));
            Assert.That(_userRepository.ExistsByPhoneNumberCallCount, Is.EqualTo(1),
                "When phone number changes, ExistsByPhoneNumberAsync must be called exactly once.");
        });
    }

    [Test]
    public async Task Handle_WhenInputsHaveWhitespace_NormalizesAndTrimsBeforeUpdating()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", phoneNumber: "0901111111", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        var command = new UpdateOrchardOwnerCommand(owner.Id, "   Owner One Trimmed   ", "   0908888888   ", owner.Email, owner.RowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(command.FullName, Is.EqualTo("Owner One Trimmed"));
            Assert.That(command.PhoneNumber, Is.EqualTo("0908888888"));
            Assert.That(owner.FullName, Is.EqualTo("Owner One Trimmed"));
            Assert.That(owner.PhoneNumber, Is.EqualTo("0908888888"));
        });
    }

    [Test]
    public async Task Handle_WhenOnlyFullNameChanged_UpdatesFullNameAndAuditsOnlyFullName()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", phoneNumber: "0901111111", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        var command = new UpdateOrchardOwnerCommand(owner.Id, "Owner One Updated", "0901111111", owner.Email, owner.RowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(owner.FullName, Is.EqualTo("Owner One Updated"));
            Assert.That(owner.PhoneNumber, Is.EqualTo("0901111111"));
            Assert.That(_changeHistoryRepository.ChangeHistories, Has.Count.EqualTo(1));
            var audit = _changeHistoryRepository.ChangeHistories[0];
            Assert.That(audit.ChangedFields, Is.EqualTo("FullName"));

            var newValues = JsonSerializer.Deserialize<Dictionary<string, string>>(audit.NewValues!);
            Assert.That(newValues, Is.Not.Null);
            Assert.That(newValues!.ContainsKey("FullName"), Is.True);
            Assert.That(newValues.ContainsKey("PhoneNumber"), Is.False);
            Assert.That(newValues["FullName"], Is.EqualTo("Owner One Updated"));
        });
    }

    [Test]
    public async Task Handle_WhenOnlyPhoneNumberChanged_UpdatesPhoneNumberAndAuditsOnlyPhoneNumber()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", phoneNumber: "0901111111", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        var command = new UpdateOrchardOwnerCommand(owner.Id, "Owner One", "0909999999", owner.Email, owner.RowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(owner.FullName, Is.EqualTo("Owner One"));
            Assert.That(owner.PhoneNumber, Is.EqualTo("0909999999"));
            Assert.That(_changeHistoryRepository.ChangeHistories, Has.Count.EqualTo(1));
            var audit = _changeHistoryRepository.ChangeHistories[0];
            Assert.That(audit.ChangedFields, Is.EqualTo("PhoneNumber"));

            var newValues = JsonSerializer.Deserialize<Dictionary<string, string>>(audit.NewValues!);
            Assert.That(newValues, Is.Not.Null);
            Assert.That(newValues!.ContainsKey("FullName"), Is.False);
            Assert.That(newValues.ContainsKey("PhoneNumber"), Is.True);
            Assert.That(newValues["PhoneNumber"], Is.EqualTo("0909999999"));
        });
    }

    [Test]
    public async Task Handle_WhenRecoveryEmailChangesForInactiveOwner_UpdatesDirectlyAndAuditsActor()
    {
        var owner = User.Create("owner1", "old@example.com", "hash", "Owner One",
            phoneNumber: "0901111111", role: Roles.OrchardOwner);
        owner.Deactivate(_timeProvider.GetUtcNow());
        await _userRepository.AddAsync(owner);
        var command = new UpdateOrchardOwnerCommand(owner.Id, owner.FullName, owner.PhoneNumber!,
            "  NEW@EXAMPLE.COM  ", owner.RowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(owner.Email, Is.EqualTo("new@example.com"));
            Assert.That(owner.IsActive, Is.False);
            Assert.That(_changeHistoryRepository.ChangeHistories, Has.Count.EqualTo(1));
            var audit = _changeHistoryRepository.ChangeHistories.Single();
            Assert.That(audit.ChangedFields, Is.EqualTo("Email"));
            Assert.That(audit.ChangedBy, Is.EqualTo(_currentUser.Id));
            Assert.That(audit.OldValues, Does.Contain("old@example.com"));
            Assert.That(audit.NewValues, Does.Contain("new@example.com"));
        });
    }

    [Test]
    public async Task Handle_WhenRecoveryEmailBelongsToAnotherUser_DoesNotChangeAnyDetails()
    {
        var owner = User.Create("owner1", "old@example.com", "hash", "Owner One",
            phoneNumber: "0901111111", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);
        await _userRepository.AddAsync(User.Create("owner2", "taken@example.com", "hash", "Other"));
        var command = new UpdateOrchardOwnerCommand(owner.Id, "Changed Name", "0902222222",
            "taken@example.com", owner.RowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(UserErrors.EmailAlreadyExists));
            Assert.That(owner.Email, Is.EqualTo("old@example.com"));
            Assert.That(owner.FullName, Is.EqualTo("Owner One"));
            Assert.That(owner.PhoneNumber, Is.EqualTo("0901111111"));
            Assert.That(_changeHistoryRepository.ChangeHistories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenBothFieldsChanged_UpdatesBothAndAuditsBoth()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", phoneNumber: "0901111111", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        var command = new UpdateOrchardOwnerCommand(owner.Id, "Owner One Updated", "0909999999", owner.Email, owner.RowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(owner.FullName, Is.EqualTo("Owner One Updated"));
            Assert.That(owner.PhoneNumber, Is.EqualTo("0909999999"));
            Assert.That(_changeHistoryRepository.ChangeHistories, Has.Count.EqualTo(1));
            var audit = _changeHistoryRepository.ChangeHistories[0];
            Assert.That(audit.ChangedFields, Is.EqualTo("FullName,PhoneNumber"));

            var newValues = JsonSerializer.Deserialize<Dictionary<string, string>>(audit.NewValues!);
            Assert.That(newValues, Is.Not.Null);
            Assert.That(newValues!["FullName"], Is.EqualTo("Owner One Updated"));
            Assert.That(newValues["PhoneNumber"], Is.EqualTo("0909999999"));
        });
    }
}
