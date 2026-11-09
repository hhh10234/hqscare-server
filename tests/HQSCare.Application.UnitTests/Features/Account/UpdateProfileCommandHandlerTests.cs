using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Account.Commands.UpdateProfile;
using HQSCare.Application.UnitTests.Common;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Domain.Errors;
using Microsoft.Extensions.Time.Testing;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Account;

[TestFixture]
public class UpdateProfileCommandHandlerTests
{
    private FakeUserRepository _userRepository;
    private FakeChangeHistoryRepository _changeHistoryRepository;
    private FakeTimeProvider _timeProvider;

    [SetUp]
    public void SetUp()
    {
        _userRepository = new FakeUserRepository();
        _changeHistoryRepository = new FakeChangeHistoryRepository();
        _timeProvider = new FakeTimeProvider(new DateTimeOffset(2026, 10, 31, 10, 0, 0, TimeSpan.Zero));
    }

    [Test]
    public async Task Handle_WhenUserNotFound_ReturnsNotFound()
    {
        var userId = Guid.NewGuid();
        var currentUser = new FakeCurrentUser(userId);
        var handler = new UpdateProfileCommandHandler(
            currentUser,
            _userRepository,
            _changeHistoryRepository,
            _timeProvider);

        var command = new UpdateProfileCommand("New Name", "0901234567");
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error.Code, Is.EqualTo(UserErrors.NotFound(userId).Code));
    }

    [Test]
    public async Task Handle_WhenOrchardOwnerOmitsPhoneNumber_ReturnsValidationFailure()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        var currentUser = new FakeCurrentUser(owner.Id);
        var handler = new UpdateProfileCommandHandler(
            currentUser,
            _userRepository,
            _changeHistoryRepository,
            _timeProvider);

        var command = new UpdateProfileCommand("New Name", null);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(ValidationErrorCodes.ValidationFailed));
            var validationError = result.Error as ValidationError;
            Assert.That(validationError, Is.Not.Null);
            Assert.That(validationError!.ValidationErrors, Has.Count.EqualTo(1));
            Assert.That(validationError.ValidationErrors[0].Field, Is.EqualTo("phoneNumber"));
            Assert.That(validationError.ValidationErrors[0].Code, Is.EqualTo(UserValidationCodes.PhoneNumberRequired));
        });
    }

    [Test]
    public async Task Handle_WhenPhoneNumberAlreadyExistsForAnotherUser_ReturnsConflict()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", phoneNumber: "0901111111", role: Roles.OrchardOwner);
        var other = User.Create("other", "other@hqscare.com", "hash", "Other User", phoneNumber: "0902222222", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);
        await _userRepository.AddAsync(other);

        var currentUser = new FakeCurrentUser(owner.Id);
        var handler = new UpdateProfileCommandHandler(
            currentUser,
            _userRepository,
            _changeHistoryRepository,
            _timeProvider);

        var command = new UpdateProfileCommand("Owner One", "0902222222");
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.That(result.IsFailure, Is.True);
        Assert.That(result.Error, Is.EqualTo(UserErrors.PhoneNumberAlreadyExists));
    }

    [Test]
    public async Task Handle_WhenSuccessful_UpdatesProfileAndWritesAudit()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", phoneNumber: "0901111111", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        var currentUser = new FakeCurrentUser(owner.Id);
        var handler = new UpdateProfileCommandHandler(
            currentUser,
            _userRepository,
            _changeHistoryRepository,
            _timeProvider);

        var command = new UpdateProfileCommand("Owner One Updated", "0909999999", owner.RowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(owner.FullName, Is.EqualTo("Owner One Updated"));
            Assert.That(owner.PhoneNumber, Is.EqualTo("0909999999"));
            Assert.That(_changeHistoryRepository.ChangeHistories, Has.Count.EqualTo(1));
            var history = _changeHistoryRepository.ChangeHistories[0];
            Assert.That(history.Action, Is.EqualTo("Update"));
            Assert.That(history.OldValues, Does.Contain("\"PhoneNumber\":\"0901111111\""));
            Assert.That(history.NewValues, Does.Contain("\"PhoneNumber\":\"0909999999\""));
        });
    }

    [Test]
    public async Task Handle_WhenRowVersionMismatch_ReturnsConcurrencyConflict()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", phoneNumber: "0901111111", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        var currentUser = new FakeCurrentUser(owner.Id);
        var handler = new UpdateProfileCommandHandler(
            currentUser,
            _userRepository,
            _changeHistoryRepository,
            _timeProvider);

        var staleRowVersion = new byte[] { 99, 99, 99, 99 };
        var command = new UpdateProfileCommand("Owner Updated", "0901111111", staleRowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsFailure, Is.True);
            Assert.That(result.Error.Code, Is.EqualTo(CommonErrors.ConcurrencyConflict.Code));
        });
    }

    [Test]
    public async Task Handle_WhenRepresentativeOmitsPhone_Succeeds()
    {
        var rep = User.Create("rep1", "rep1@hqscare.com", "hash", "Representative One", phoneNumber: null, role: Roles.CooperativeRepresentative);
        await _userRepository.AddAsync(rep);

        var currentUser = new FakeCurrentUser(rep.Id);
        var handler = new UpdateProfileCommandHandler(
            currentUser,
            _userRepository,
            _changeHistoryRepository,
            _timeProvider);

        var command = new UpdateProfileCommand("Representative One Updated", null, rep.RowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(rep.FullName, Is.EqualTo("Representative One Updated"));
            Assert.That(rep.PhoneNumber, Is.Null);
        });
    }

    [Test]
    public async Task Handle_WhenNoFieldsChangedAfterNormalization_ReturnsSuccessWithoutWritingAudit()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", phoneNumber: "0901111111", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        var currentUser = new FakeCurrentUser(owner.Id);
        var handler = new UpdateProfileCommandHandler(
            currentUser,
            _userRepository,
            _changeHistoryRepository,
            _timeProvider);

        var command = new UpdateProfileCommand("  Owner One  ", " 0901111111 ", owner.RowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_changeHistoryRepository.ChangeHistories, Is.Empty);
        });
    }

    [Test]
    public async Task Handle_WhenOnlyFullNameChanged_AuditsOnlyFullName()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", phoneNumber: "0901111111", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        var currentUser = new FakeCurrentUser(owner.Id);
        var handler = new UpdateProfileCommandHandler(
            currentUser,
            _userRepository,
            _changeHistoryRepository,
            _timeProvider);

        var command = new UpdateProfileCommand("Owner One New", "0901111111", owner.RowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_changeHistoryRepository.ChangeHistories, Has.Count.EqualTo(1));
            var history = _changeHistoryRepository.ChangeHistories[0];
            Assert.That(history.ChangedFields, Is.EqualTo("FullName"));
            Assert.That(history.OldValues, Does.Contain("\"FullName\":\"Owner One\""));
            Assert.That(history.OldValues, Does.Not.Contain("PhoneNumber"));
            Assert.That(history.NewValues, Does.Contain("\"FullName\":\"Owner One New\""));
            Assert.That(history.NewValues, Does.Not.Contain("PhoneNumber"));
        });
    }

    [Test]
    public async Task Handle_WhenOnlyPhoneNumberChanged_AuditsOnlyPhoneNumber()
    {
        var owner = User.Create("owner1", "owner1@hqscare.com", "hash", "Owner One", phoneNumber: "0901111111", role: Roles.OrchardOwner);
        await _userRepository.AddAsync(owner);

        var currentUser = new FakeCurrentUser(owner.Id);
        var handler = new UpdateProfileCommandHandler(
            currentUser,
            _userRepository,
            _changeHistoryRepository,
            _timeProvider);

        var command = new UpdateProfileCommand("Owner One", "0902222222", owner.RowVersion);
        var result = await handler.Handle(command, CancellationToken.None);

        Assert.Multiple(() =>
        {
            Assert.That(result.IsSuccess, Is.True);
            Assert.That(_changeHistoryRepository.ChangeHistories, Has.Count.EqualTo(1));
            var history = _changeHistoryRepository.ChangeHistories[0];
            Assert.That(history.ChangedFields, Is.EqualTo("PhoneNumber"));
            Assert.That(history.OldValues, Does.Contain("\"PhoneNumber\":\"0901111111\""));
            Assert.That(history.OldValues, Does.Not.Contain("FullName"));
            Assert.That(history.NewValues, Does.Contain("\"PhoneNumber\":\"0902222222\""));
            Assert.That(history.NewValues, Does.Not.Contain("FullName"));
        });
    }
}
