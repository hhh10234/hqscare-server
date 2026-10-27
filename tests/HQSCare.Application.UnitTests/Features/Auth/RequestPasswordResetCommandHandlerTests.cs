using HQSCare.Application.Features.Auth.Commands.RequestPasswordReset;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Entities;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Auth;

[TestFixture]
public class RequestPasswordResetCommandHandlerTests
{
    private FakeUserRepository _userRepository = null!;
    private FakePasswordResetRepository _passwordResetRepository = null!;
    private FakePasswordResetCodeService _codeService = null!;
    private FakeTimeProvider _timeProvider = null!;
    private RecordingLogger<RequestPasswordResetCommandHandler> _logger = null!;
    private RequestPasswordResetCommandHandler _handler = null!;
    private DateTimeOffset _now;

    [SetUp]
    public void SetUp()
    {
        _now = new DateTimeOffset(2026, 10, 26, 10, 0, 0, TimeSpan.Zero);
        _timeProvider = new FakeTimeProvider(_now);
        _userRepository = new FakeUserRepository();
        _passwordResetRepository = new FakePasswordResetRepository();
        _codeService = new FakePasswordResetCodeService();
        _logger = new RecordingLogger<RequestPasswordResetCommandHandler>();

        _handler = new RequestPasswordResetCommandHandler(
            _userRepository,
            _passwordResetRepository,
            _codeService,
            _timeProvider,
            _logger);
    }

    [Test]
    public async Task Handle_WhenUserDoesNotExist_ReturnsSuccessAndEnqueuesSyntheticDiscardedJob()
    {
        var command = new RequestPasswordResetCommand("nonexistent@hqscare.com");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_passwordResetRepository.Deliveries, Has.Count.EqualTo(1));
            Assert.That(_passwordResetRepository.Deliveries[0].Status, Is.EqualTo(PasswordResetDeliveryStatus.Discarded));
            Assert.That(_passwordResetRepository.Deliveries[0].UserId, Is.Not.EqualTo(Guid.Empty));
            Assert.That(_passwordResetRepository.Deliveries[0].Generation, Is.EqualTo(1));
            Assert.That(_passwordResetRepository.Coordinations, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenUserIsInactive_ReturnsSuccessAndEnqueuesSyntheticDiscardedJob()
    {
        var user = User.Create("inactive_user", "inactive@hqscare.com", "hash", "Inactive User");
        user.Deactivate(_now);
        await _userRepository.AddAsync(user);

        var command = new RequestPasswordResetCommand("inactive@hqscare.com");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_passwordResetRepository.Deliveries, Has.Count.EqualTo(1));
            Assert.That(_passwordResetRepository.Deliveries[0].Status, Is.EqualTo(PasswordResetDeliveryStatus.Discarded));
            Assert.That(_passwordResetRepository.Deliveries[0].UserId, Is.Not.EqualTo(Guid.Empty));
            Assert.That(_passwordResetRepository.Deliveries[0].Generation, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task Handle_WhenCooldownActive_ReturnsSuccessWithoutEnqueuingJob()
    {
        var user = User.Create("active_user", "active@hqscare.com", "hash", "Active User");
        await _userRepository.AddAsync(user);

        _codeService.CheckCooldownResult = false; // Cooldown not elapsed

        var command = new RequestPasswordResetCommand("active@hqscare.com");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_passwordResetRepository.Deliveries, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenUserActiveAndFirstRequest_CreatesCoordinationAndDelivery()
    {
        var user = User.Create("active_user", "active@hqscare.com", "hash", "Active User");
        await _userRepository.AddAsync(user);

        var command = new RequestPasswordResetCommand("Active@HqsCare.com");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_passwordResetRepository.Coordinations, Has.Count.EqualTo(1));
            Assert.That(_passwordResetRepository.Deliveries, Has.Count.EqualTo(1));

            var coord = _passwordResetRepository.Coordinations[0];
            Assert.That(coord.UserId, Is.EqualTo(user.Id));
            Assert.That(coord.LatestCommittedGeneration, Is.EqualTo(1));

            var delivery = _passwordResetRepository.Deliveries[0];
            Assert.That(delivery.UserId, Is.EqualTo(user.Id));
            Assert.That(delivery.Generation, Is.EqualTo(1));
            Assert.That(delivery.AttemptNumber, Is.EqualTo(0));
            Assert.That(delivery.Status, Is.EqualTo(PasswordResetDeliveryStatus.Pending));
        });
    }

    [Test]
    public async Task Handle_WhenCoordinationExists_IncrementsGenerationAndCreatesNewDelivery()
    {
        var user = User.Create("active_user", "active@hqscare.com", "hash", "Active User");
        await _userRepository.AddAsync(user);

        var coord = PasswordResetCoordination.Create(user.Id, initialGeneration: 1);
        await _passwordResetRepository.AddCoordinationAsync(coord);

        var command = new RequestPasswordResetCommand("active@hqscare.com");

        var result = await _handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(coord.LatestCommittedGeneration, Is.EqualTo(2));
            Assert.That(_passwordResetRepository.Deliveries, Has.Count.EqualTo(1));

            var delivery = _passwordResetRepository.Deliveries[0];
            Assert.That(delivery.Generation, Is.EqualTo(2));
            Assert.That(delivery.AttemptNumber, Is.EqualTo(0));
        });
    }
}
