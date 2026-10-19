using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Common.Logging;
using HQSCare.Application.Features.Auth.Commands.Register;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using HQSCare.Domain.Repositories;
using Microsoft.Extensions.Logging;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Auth;

[TestFixture]
public class RegisterCommandTests
{
    private FakeUserRepository _userRepository;
    private FakePasswordHasher _passwordHasher;
    private FakeClientIpProvider _clientIpProvider;
    private SecurityLogCollector _securityLogCollector;
    private RecordingLogger<RegisterCommandHandler> _logger;
    private TestServiceProvider _serviceProvider;
    private RegisterCommandHandler _handler;

    [SetUp]
    public void SetUp()
    {
        _userRepository = new FakeUserRepository();
        _passwordHasher = new FakePasswordHasher();
        _clientIpProvider = new FakeClientIpProvider("10.0.0.8");
        _securityLogCollector = new SecurityLogCollector();
        _logger = new RecordingLogger<RegisterCommandHandler>();

        _serviceProvider = new TestServiceProvider();
        _serviceProvider.Register<IUserRepository>(_userRepository);
        _serviceProvider.Register<IPasswordHasher>(_passwordHasher);
        _serviceProvider.Register<IClientIpProvider>(_clientIpProvider);
        _serviceProvider.Register<ISecurityLogCollector>(_securityLogCollector);
        _serviceProvider.Register<ILogger<RegisterCommandHandler>>(_logger);

        _handler = TestHandlerFactory.Create<RegisterCommandHandler>(_serviceProvider);
    }

    [Test]
    public async Task Register_WhenEmailAlreadyExists_ReturnsConflict()
    {
        // Arrange
        var existingUser = User.Create("existing@hqscare.com", "hash", "Existing User");
        await _userRepository.AddAsync(existingUser);

        var command = new RegisterCommand("existing@hqscare.com", "Password123!", "New User", null);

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
    public async Task Register_WhenValid_ReturnsSuccessWithUserId()
    {
        // Arrange
        var command = new RegisterCommand("newuser@hqscare.com", "Password123!", "New User", "0901234567");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(result.Value, Is.Not.EqualTo(Guid.Empty));
            Assert.That(_userRepository.Users, Has.Count.EqualTo(1));
            Assert.That(_userRepository.Users[0].Email, Is.EqualTo("newuser@hqscare.com"));
            Assert.That(_userRepository.Users[0].PasswordHash, Is.EqualTo("hashed_Password123!"));
        });
    }

    #region Security Event Logging Tests

    [Test]
    public async Task Register_WhenValid_EnqueuesUserRegisteredAndLogsAfterCollectorExecution()
    {
        // Arrange
        var command = new RegisterCommand("newuser@hqscare.com", "Password123!", "New User", "0901234567");

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert before save: not logged yet
        Assert.That(result.IsSuccess, Is.True);
        Assert.That(_logger.Entries, Is.Empty, "UserRegistered must NOT log before UoW SaveChanges succeeds.");

        // Simulate UnitOfWorkBehaviour executing the queued actions on save success
        _securityLogCollector.Execute();

        // Assert after save
        Assert.Multiple(() =>
        {
            Assert.That(_logger.Entries, Has.Count.EqualTo(1));
            var entry = _logger.Entries[0];
            Assert.That(entry.EventId.Id, Is.EqualTo(9007));
            Assert.That(entry.EventId.Name, Is.EqualTo("UserRegistered"));
            Assert.That(entry.Level, Is.EqualTo(LogLevel.Information));
            Assert.That(entry.Fields["UserId"], Is.EqualTo(result.Value));
            Assert.That(entry.Fields["ClientIp"], Is.EqualTo("10.0.0.8"));

            // PII protection: no raw email or password in message
            Assert.That(entry.Message, Does.Not.Contain("newuser@hqscare.com"));
            Assert.That(entry.Message, Does.Not.Contain("Password123!"));
        });
    }

    [Test]
    public async Task Register_WhenEmailAlreadyExists_DoesNotLogSecurityEvent()
    {
        // Arrange
        var existingUser = User.Create("existing@hqscare.com", "hash", "Existing User");
        await _userRepository.AddAsync(existingUser);
        var command = new RegisterCommand("existing@hqscare.com", "Password123!", "New User", null);

        // Act
        var result = await _handler.Handle(command, CancellationToken.None);

        // Assert
        Assert.That(result.IsFailure, Is.True);
        Assert.That(_logger.Entries, Is.Empty, "EmailAlreadyExists must not log security event.");
        _securityLogCollector.Execute();
        Assert.That(_logger.Entries, Is.Empty);
    }

    #endregion
}
