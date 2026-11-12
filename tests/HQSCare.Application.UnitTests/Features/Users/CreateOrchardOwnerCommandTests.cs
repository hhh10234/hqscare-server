using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Features.Users.Commands.CreateOrchardOwner;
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
public class CreateOrchardOwnerCommandTests
{
    private FakeUserRepository _userRepository;
    private FakeMemberOrchardRepository _orchardRepository;
    private FakePasswordHasher _passwordHasher;
    private FakeChangeHistoryRepository _changeHistoryRepository;
    private FakePasswordChangeGateService _passwordChangeGateService;
    private FakeCurrentUser _currentUser;
    private FakeTimeProvider _timeProvider;
    private FakeClientIpProvider _clientIpProvider;
    private SecurityLogCollector _securityLogCollector;
    private RecordingLogger<CreateOrchardOwnerCommandHandler> _logger;
    private TestServiceProvider _serviceProvider;
    private CreateOrchardOwnerCommandHandler _handler;

    [SetUp]
    public void SetUp()
    {
        _userRepository = new FakeUserRepository();
        _orchardRepository = new FakeMemberOrchardRepository();
        _passwordHasher = new FakePasswordHasher();
        _changeHistoryRepository = new FakeChangeHistoryRepository();
        _passwordChangeGateService = new FakePasswordChangeGateService();
        _currentUser = new FakeCurrentUser(Guid.NewGuid());
        _timeProvider = new FakeTimeProvider(new DateTimeOffset(2026, 10, 31, 10, 0, 0, TimeSpan.Zero));
        _clientIpProvider = new FakeClientIpProvider("10.0.0.8");
        _securityLogCollector = new SecurityLogCollector();
        _logger = new RecordingLogger<CreateOrchardOwnerCommandHandler>();

        _serviceProvider = new TestServiceProvider();
        _serviceProvider.Register<IUserRepository>(_userRepository);
        _serviceProvider.Register<IMemberOrchardRepository>(_orchardRepository);
        _serviceProvider.Register<IChangeHistoryRepository>(_changeHistoryRepository);
        _serviceProvider.Register<IPasswordChangeGateService>(_passwordChangeGateService);
        _serviceProvider.Register<IPasswordHasher>(_passwordHasher);
        _serviceProvider.Register<ICurrentUser>(_currentUser);
        _serviceProvider.Register<TimeProvider>(_timeProvider);
        _serviceProvider.Register<IClientIpProvider>(_clientIpProvider);
        _serviceProvider.Register<ISecurityLogCollector>(_securityLogCollector);
        _serviceProvider.Register<ILogger<CreateOrchardOwnerCommandHandler>>(_logger);

        _handler = TestHandlerFactory.Create<CreateOrchardOwnerCommandHandler>(_serviceProvider);
    }

    [Test]
    public async Task Handle_WhenUsernameAlreadyExists_ReturnsConflict()
    {
        // Arrange
        var existingUser = User.Create("existing_user", "existing@hqscare.com", "hash", "Existing User");
        await _userRepository.AddAsync(existingUser);

        var orchard = MemberOrchard.Create("ORCH-01", "Orchard 1", "Address 1");
        _orchardRepository.Orchards.Add(orchard);

        var command = new CreateOrchardOwnerCommand(
            "existing_user",
            "new@hqscare.com",
            "New Owner",
            "0912345678",
            "Password123!",
            orchard.Id);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(UserErrors.UsernameAlreadyExists));
        });
    }

    [Test]
    public async Task Handle_WhenEmailAlreadyExists_ReturnsConflict()
    {
        // Arrange
        var existingUser = User.Create("user_one", "existing@hqscare.com", "hash", "Existing User");
        await _userRepository.AddAsync(existingUser);

        var orchard = MemberOrchard.Create("ORCH-01", "Orchard 1", "Address 1");
        _orchardRepository.Orchards.Add(orchard);

        var command = new CreateOrchardOwnerCommand(
            "new_user",
            "existing@hqscare.com",
            "New Owner",
            "0912345678",
            "Password123!",
            orchard.Id);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(UserErrors.EmailAlreadyExists));
        });
    }

    [Test]
    public async Task Handle_WhenOrchardNotFound_ReturnsNotFound()
    {
        // Arrange
        var nonExistentOrchardId = Guid.NewGuid();
        var command = new CreateOrchardOwnerCommand(
            "new_user",
            "new@hqscare.com",
            "New Owner",
            "0912345678",
            "Password123!",
            nonExistentOrchardId);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.NotFound(nonExistentOrchardId)));
        });
    }

    [Test]
    public async Task Handle_WhenOrchardAlreadyHasOwner_ReturnsAlreadyHasOwner()
    {
        // Arrange
        var existingOwner = User.Create("existing_owner", "owner@hqscare.com", "hash", "Existing Owner");
        await _userRepository.AddAsync(existingOwner);

        var orchard = MemberOrchard.Create("ORCH-01", "Orchard 1", "Address 1", ownerId: existingOwner.Id);
        _orchardRepository.Orchards.Add(orchard);

        var command = new CreateOrchardOwnerCommand(
            "new_user",
            "new@hqscare.com",
            "New Owner",
            "0912345678",
            "Password123!",
            orchard.Id);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error, Is.EqualTo(MemberOrchardErrors.AlreadyHasOwner));
        });
    }

    [Test]
    public async Task Handle_WhenValid_CreatesUserAssignsOwnerToOrchardAndEnqueuesSecurityLog()
    {
        // Arrange
        var orchard = MemberOrchard.Create("ORCH-01", "Orchard 1", "Address 1");
        _orchardRepository.Orchards.Add(orchard);

        var command = new CreateOrchardOwnerCommand(
            "new_orchard_owner",
            "new_owner@hqscare.com",
            "New Owner",
            "0912345678",
            "Password123!",
            orchard.Id);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value.Id, Is.Not.EqualTo(Guid.Empty));

            var createdUser = _userRepository.Users.FirstOrDefault(u => u.Id == result.Value.Id);
            Assert.That(createdUser, Is.Not.Null);
            Assert.That(createdUser!.Username, Is.EqualTo("new_orchard_owner"));
            Assert.That(createdUser.Email, Is.EqualTo("new_owner@hqscare.com"));
            Assert.That(createdUser.Role, Is.EqualTo(Roles.OrchardOwner));
            Assert.That(createdUser.PhoneNumber, Is.EqualTo("0912345678"));
            Assert.That(createdUser.MustChangePassword, Is.True);

            Assert.That(orchard.OwnerId, Is.EqualTo(createdUser.Id));

            // Security log check before commit
            Assert.That(_logger.Entries, Is.Empty);
        });

        // Simulate post-commit execution
        _securityLogCollector.Execute();

        Assert.Multiple(() =>
        {
            Assert.That(_logger.Entries, Has.Count.EqualTo(1));
            var entry = _logger.Entries[0];
            Assert.That(entry.EventId.Id, Is.EqualTo(9007));
            Assert.That(entry.EventId.Name, Is.EqualTo("UserRegistered"));
            Assert.That(entry.Fields["UserId"], Is.EqualTo(result.Value.Id));
            Assert.That(entry.Fields["ClientIp"], Is.EqualTo("10.0.0.8"));
        });
    }
}
