using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Users.Commands.UnlockOrchardOwner;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Enums;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Users;

[TestFixture]
public class UnlockOrchardOwnerCommandTests
{
    private FakeUserRepository _userRepository;
    private FakeLoginAttemptService _loginAttemptService;
    private FakeChangeHistoryRepository _changeHistoryRepository;
    private FakeCurrentUser _currentUser;
    private FakeTimeProvider _timeProvider;
    private TestServiceProvider _serviceProvider;
    private UnlockOrchardOwnerCommandHandler _handler;

    [SetUp]
    public void SetUp()
    {
        _userRepository = new FakeUserRepository();
        _loginAttemptService = new FakeLoginAttemptService();
        _changeHistoryRepository = new FakeChangeHistoryRepository();
        _currentUser = new FakeCurrentUser(Guid.NewGuid());
        _timeProvider = new FakeTimeProvider(new DateTimeOffset(2026, 10, 31, 10, 0, 0, TimeSpan.Zero));

        _serviceProvider = new TestServiceProvider();
        _serviceProvider.Register<IUserRepository>(_userRepository);
        _serviceProvider.Register<ILoginAttemptService>(_loginAttemptService);
        _serviceProvider.Register<IChangeHistoryRepository>(_changeHistoryRepository);
        _serviceProvider.Register<ICurrentUser>(_currentUser);
        _serviceProvider.Register<TimeProvider>(_timeProvider);

        _handler = TestHandlerFactory.Create<UnlockOrchardOwnerCommandHandler>(_serviceProvider);
    }

    [Test]
    public async Task Handle_WhenUserNotFound_ReturnsNotFound()
    {
        var targetId = Guid.NewGuid();
        var command = new UnlockOrchardOwnerCommand(targetId, Reason: "Identity verified in person");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(UserErrors.NotFound(targetId).Code));
    }

    [Test]
    public async Task Handle_WhenUserNotOrchardOwner_ReturnsCannotModifyNonOrchardOwner()
    {
        var admin = User.Create("admin", "admin@hqscare.com", "hash", "Admin User", role: Roles.CooperativeRepresentative);
        await _userRepository.AddAsync(admin);

        var command = new UnlockOrchardOwnerCommand(admin.Id, Reason: "Identity verified in person");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(UserErrors.CannotModifyNonOrchardOwner));
    }

    [Test]
    public async Task Handle_WhenAccountIsInactive_ReturnsAccountInactiveWithoutMutation()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", role: Roles.OrchardOwner);
        owner.Deactivate(_timeProvider.GetUtcNow().AddDays(-1));
        await _userRepository.AddAsync(owner);
        _loginAttemptService.LockedUsernames.Add(owner.Username);

        var command = new UnlockOrchardOwnerCommand(owner.Id, Reason: "Identity verified in person");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(UserErrors.AccountInactive));
            Assert.That(_loginAttemptService.LockedUsernames.Contains(owner.Username), Is.True);
            Assert.That(_changeHistoryRepository.ChangeHistories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenAccountNotLocked_ReturnsAccountNotLocked()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        var command = new UnlockOrchardOwnerCommand(owner.Id, Reason: "Identity verified in person");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Error, Is.EqualTo(UserErrors.AccountNotLocked));
            Assert.That(_changeHistoryRepository.ChangeHistories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenAccountNotLocked_PreservesFailureCounter()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);
        _loginAttemptService.FailCounts[owner.Username] = 3;

        var result = await _handler.Handle(
            new UnlockOrchardOwnerCommand(owner.Id, Reason: "Identity verified in person"), CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(UserErrors.AccountNotLocked));
            Assert.That(_loginAttemptService.FailCounts[owner.Username], Is.EqualTo(3));
            Assert.That(_changeHistoryRepository.ChangeHistories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenUnlockIsRepeated_ReturnsConflictWithoutAnotherAudit()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);
        _loginAttemptService.LockedUsernames.Add(owner.Username);
        var command = new UnlockOrchardOwnerCommand(owner.Id, Reason: "Identity verified in person");

        var firstResult = await _handler.Handle(command, CancellationToken.None);
        var secondResult = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(firstResult.IsSuccess, Is.True);
            Assert.That(secondResult.IsFailure, Is.True);
            Assert.That(secondResult.Error, Is.EqualTo(UserErrors.AccountNotLocked));
            Assert.That(_changeHistoryRepository.ChangeHistories, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task Handle_WhenAccountIsLocked_UnlocksAndWritesAudit()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);
        _loginAttemptService.LockedUsernames.Add(owner.Username);
        _loginAttemptService.FailCounts[owner.Username] = 5;
        var originalPasswordHash = owner.PasswordHash;

        var command = new UnlockOrchardOwnerCommand(owner.Id, Reason: "  Identity verified in person  ");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_loginAttemptService.LockedUsernames.Contains(owner.Username), Is.False);
            Assert.That(_changeHistoryRepository.ChangeHistories, Has.Count.EqualTo(1));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].Action, Is.EqualTo("StatusChange"));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].Reason, Is.EqualTo("Identity verified in person"));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].EntityType, Is.EqualTo("User"));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].EntityId, Is.EqualTo(owner.Id));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].ChangedBy, Is.EqualTo(_currentUser.Id));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].ChangedBy, Is.Not.EqualTo(owner.Id));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].ActorType, Is.EqualTo(ActorType.User));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].ChangedAt, Is.EqualTo(_timeProvider.GetUtcNow()));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].ChangedFields, Is.EqualTo("LockoutStatus"));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].OldValues, Is.EqualTo("{\"LockoutStatus\":\"Locked\"}"));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].NewValues, Is.EqualTo("{\"LockoutStatus\":\"Unlocked\"}"));
            Assert.That(_loginAttemptService.FailCounts.ContainsKey(owner.Username), Is.False);
            Assert.That(owner.IsActive, Is.True);
            Assert.That(owner.PasswordHash, Is.EqualTo(originalPasswordHash));
        });
    }
}
