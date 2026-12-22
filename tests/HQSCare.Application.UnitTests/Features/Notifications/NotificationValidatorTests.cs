using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Notifications.Commands.OpenNotification;
using HQSCare.Application.Features.Notifications.Queries.GetNotifications;
using NUnit.Framework;
using HQSCare.Application.Features.Notifications.Validation;

namespace HQSCare.Application.UnitTests.Features.Notifications;

[TestFixture]
public class NotificationValidatorTests
{
    private DefaultPaginatedQueryValidator _getValidator = null!;
    private OpenNotificationCommandValidator _openValidator = null!;

    [SetUp]
    public void SetUp()
    {
        _getValidator = DefaultPaginatedQueryValidator.Instance;
        _openValidator = new OpenNotificationCommandValidator();
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void GetNotifications_InvalidPageNumber_ShouldHaveValidationError(int pageNumber)
    {
        var query = new GetNotificationsQuery(pageNumber, 20, null);
        var result = _getValidator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageNumber)
            .WithErrorCode(CommonValidationCodes.PageNumberOutOfRange);
    }

    [TestCase(0)]
    [TestCase(-5)]
    [TestCase(101)]
    public void GetNotifications_InvalidPageSize_ShouldHaveValidationError(int pageSize)
    {
        var query = new GetNotificationsQuery(1, pageSize, null);
        var result = _getValidator.TestValidate(query);

        result.ShouldHaveValidationErrorFor(x => x.PageSize)
            .WithErrorCode(CommonValidationCodes.PageSizeOutOfRange);
    }

    [Test]
    public void GetNotifications_ValidParameters_ShouldNotHaveValidationErrors()
    {
        var query = new GetNotificationsQuery(1, 20, true);
        var result = _getValidator.TestValidate(query);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void OpenNotification_EmptyId_ShouldHaveValidationError()
    {
        var command = new OpenNotificationCommand(Guid.Empty);
        var result = _openValidator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.NotificationId)
            .WithErrorCode(NotificationValidationCodes.IdRequired);
    }

    [Test]
    public void OpenNotification_ValidId_ShouldNotHaveValidationErrors()
    {
        var command = new OpenNotificationCommand(Guid.NewGuid());
        var result = _openValidator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }
}
