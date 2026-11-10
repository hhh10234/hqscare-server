using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Features.Users.Commands.ToggleOrchardOwnerStatus;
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
public class ToggleOrchardOwnerStatusCommandTests
{
    private FakeUserRepository _userRepository;
    private FakeChangeHistoryRepository _changeHistoryRepository;
    private FakeTokenRevocationService _tokenRevocationService;
    private FakeCurrentUser _currentUser;
    private FakeTimeProvider _timeProvider;
    private FakeClientIpProvider _clientIpProvider;
    private SecurityLogCollector _securityLogCollector;
    private RecordingLogger<ToggleOrchardOwnerStatusCommandHandler> _logger;
    private TestServiceProvider _serviceProvider;
    private ToggleOrchardOwnerStatusCommandHandler _handler;

    [SetUp]
    public void SetUp()
    {
        _userRepository = new FakeUserRepository();
        _changeHistoryRepository = new FakeChangeHistoryRepository();
        _tokenRevocationService = new FakeTokenRevocationService();
        _currentUser = new FakeCurrentUser(Guid.NewGuid());
        _timeProvider = new FakeTimeProvider(new DateTimeOffset(2026, 10, 31, 10, 0, 0, TimeSpan.Zero));
        _clientIpProvider = new FakeClientIpProvider("10.0.0.9");
        _securityLogCollector = new SecurityLogCollector();
        _logger = new RecordingLogger<ToggleOrchardOwnerStatusCommandHandler>();

        _serviceProvider = new TestServiceProvider();
        _serviceProvider.Register<IUserRepository>(_userRepository);
        _serviceProvider.Register<IChangeHistoryRepository>(_changeHistoryRepository);
        _serviceProvider.Register<ITokenRevocationService>(_tokenRevocationService);
        _serviceProvider.Register<ICurrentUser>(_currentUser);
        _serviceProvider.Register<TimeProvider>(_timeProvider);
        _serviceProvider.Register<IClientIpProvider>(_clientIpProvider);
        _serviceProvider.Register<ISecurityLogCollector>(_securityLogCollector);
        _serviceProvider.Register<ILogger<ToggleOrchardOwnerStatusCommandHandler>>(_logger);

        _handler = TestHandlerFactory.Create<ToggleOrchardOwnerStatusCommandHandler>(_serviceProvider);
    }

    [Test]
    public async Task Handle_WhenUserNotFound_ReturnsNotFound()
    {
        var targetId = Guid.NewGuid();
        var command = new ToggleOrchardOwnerStatusCommand(targetId, IsActive: false, Reason: "Audit compliance", RowVersion: [1, 2, 3]);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(UserErrors.NotFound(targetId).Code));
    }

    [Test]
    public async Task Handle_WhenUserNotOrchardOwner_ReturnsCannotModifyNonOrchardOwner()
    {
        var admin = User.Create("admin", "admin@hqscare.com", "hash", "Admin User", role: Roles.CooperativeRepresentative);
        await _userRepository.AddAsync(admin);

        var command = new ToggleOrchardOwnerStatusCommand(admin.Id, IsActive: false, Reason: "Audit compliance", RowVersion: admin.RowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(UserErrors.CannotModifyNonOrchardOwner));
    }

    [Test]
    public async Task Handle_WhenRowVersionIsStale_ReturnsConcurrencyConflictEvenIfStatusMatches()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        var staleVersion = new byte[] { 9, 8, 7, 6, 5, 4, 3, 2 };
        var command = new ToggleOrchardOwnerStatusCommand(owner.Id, IsActive: true, Reason: "Re-activating active", RowVersion: staleVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(CommonErrors.ConcurrencyConflict));
    }

    [Test]
    public async Task Handle_WhenStatusAlreadyMatchesWithCurrentVersion_ReturnsStatusAlreadySetWithoutAudit()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        var command = new ToggleOrchardOwnerStatusCommand(owner.Id, IsActive: true, Reason: "Re-activating active", RowVersion: owner.RowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(UserErrors.StatusAlreadySet));
            Assert.That(_changeHistoryRepository.ChangeHistories, Is.Empty);
            Assert.That(_tokenRevocationService.RevocationCutoffs.ContainsKey(owner.Id), Is.False);
        });
    }

    [Test]
    public async Task Handle_WhenDeactivating_RevokesTokensAndWritesAudit()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        var command = new ToggleOrchardOwnerStatusCommand(owner.Id, IsActive: false, Reason: "Suspension due to review", RowVersion: owner.RowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(owner.IsActive, Is.False);
            Assert.That(_tokenRevocationService.RevocationCutoffs.ContainsKey(owner.Id), Is.True);
            Assert.That(_changeHistoryRepository.ChangeHistories, Has.Count.EqualTo(1));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].Action, Is.EqualTo("StatusChange"));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].Reason, Is.EqualTo("Suspension due to review"));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].OldValues, Is.EqualTo("{\"IsActive\":\"Active\"}"));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].NewValues, Is.EqualTo("{\"IsActive\":\"Inactive\"}"));
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public async Task Handle_WhenActivatingWithoutReason_RecordsActivationWithoutChangingPassword(string? reason)
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "original-hash", "Owner One");
        owner.Deactivate(_timeProvider.GetUtcNow().AddDays(-1));
        await _userRepository.AddAsync(owner);

        var command = new ToggleOrchardOwnerStatusCommand(owner.Id, true, reason, owner.RowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(owner.IsActive, Is.True);
            Assert.That(owner.IsDeleted, Is.False);
            Assert.That(owner.PasswordHash, Is.EqualTo("original-hash"));
            Assert.That(_tokenRevocationService.RevocationCutoffs.ContainsKey(owner.Id), Is.False);
            Assert.That(_changeHistoryRepository.ChangeHistories, Has.Count.EqualTo(1));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].Reason, Is.Null);
            Assert.That(_changeHistoryRepository.ChangeHistories[0].ChangedBy, Is.EqualTo(_currentUser.Id));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].OldValues, Is.EqualTo("{\"IsActive\":\"Inactive\"}"));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].NewValues, Is.EqualTo("{\"IsActive\":\"Active\"}"));
        });
    }

    [Test]
    public async Task Handle_WhenActivating_ActivatesUserAndWritesAudit()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", role: Roles.OrchardOwner);
        owner.Deactivate(_timeProvider.GetUtcNow().AddDays(-1));
        await _userRepository.AddAsync(owner);

        var command = new ToggleOrchardOwnerStatusCommand(owner.Id, IsActive: true, Reason: "Reinstatement after review", RowVersion: owner.RowVersion);

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(owner.IsActive, Is.True);
            Assert.That(_changeHistoryRepository.ChangeHistories, Has.Count.EqualTo(1));
            Assert.That(_changeHistoryRepository.ChangeHistories[0].Action, Is.EqualTo("StatusChange"));
        });
    }
}
