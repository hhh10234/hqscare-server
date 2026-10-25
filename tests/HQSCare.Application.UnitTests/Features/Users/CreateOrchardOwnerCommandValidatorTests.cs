using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Users.Commands.CreateOrchardOwner;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Users;

[TestFixture]
public class CreateOrchardOwnerCommandValidatorTests
{
    private CreateOrchardOwnerCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new CreateOrchardOwnerCommandValidator();
    }

    [Test]
    public void Validate_WhenCommandIsValid_ShouldNotHaveAnyValidationErrors()
    {
        // Arrange
        var command = new CreateOrchardOwnerCommand(
            "valid_username.01",
            "valid.email@hqscare.com",
            "Valid Full Name",
            "0912345678",
            "ValidPassword123!",
            Guid.NewGuid());

        // Act
        var result = _validator.TestValidate(command);

        // Assert
        result.ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenUsernameEmpty_ShouldHaveUsernameRequired(string? username)
    {
        // Arrange
        var command = new CreateOrchardOwnerCommand(
            username!,
            "valid@hqscare.com",
            "Valid Full Name",
            null,
            "ValidPassword123!",
            Guid.NewGuid());

        // Act
        var result = _validator.TestValidate(command);

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.Username)
            .WithErrorCode(UserValidationCodes.UsernameRequired);
    }

    [TestCase("ab")]
    public void Validate_WhenUsernameTooShort_ShouldHaveUsernameTooShort(string username)
    {
        // Arrange
        var command = new CreateOrchardOwnerCommand(
            username,
            "valid@hqscare.com",
            "Valid Full Name",
            null,
            "ValidPassword123!",
            Guid.NewGuid());

        // Act
        var result = _validator.TestValidate(command);

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.Username)
            .WithErrorCode(UserValidationCodes.UsernameTooShort);
    }

    [Test]
    public void Validate_WhenUsernameTooLong_ShouldHaveUsernameTooLong()
    {
        // Arrange
        var longUsername = new string('a', 51);
        var command = new CreateOrchardOwnerCommand(
            longUsername,
            "valid@hqscare.com",
            "Valid Full Name",
            null,
            "ValidPassword123!",
            Guid.NewGuid());

        // Act
        var result = _validator.TestValidate(command);

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.Username)
            .WithErrorCode(UserValidationCodes.UsernameTooLong);
    }

    [TestCase("user name")]
    [TestCase("user@name")]
    [TestCase("user#name")]
    public void Validate_WhenUsernameInvalidFormat_ShouldHaveUsernameInvalidFormat(string username)
    {
        // Arrange
        var command = new CreateOrchardOwnerCommand(
            username,
            "valid@hqscare.com",
            "Valid Full Name",
            null,
            "ValidPassword123!",
            Guid.NewGuid());

        // Act
        var result = _validator.TestValidate(command);

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.Username)
            .WithErrorCode(UserValidationCodes.UsernameInvalidFormat);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenEmailEmpty_ShouldHaveEmailRequired(string? email)
    {
        // Arrange
        var command = new CreateOrchardOwnerCommand(
            "valid_user",
            email!,
            "Valid Full Name",
            null,
            "ValidPassword123!",
            Guid.NewGuid());

        // Act
        var result = _validator.TestValidate(command);

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorCode(UserValidationCodes.EmailRequired);
    }

    [TestCase("invalid-email")]
    [TestCase("user@")]
    public void Validate_WhenEmailInvalidFormat_ShouldHaveEmailInvalidFormat(string email)
    {
        // Arrange
        var command = new CreateOrchardOwnerCommand(
            "valid_user",
            email,
            "Valid Full Name",
            null,
            "ValidPassword123!",
            Guid.NewGuid());

        // Act
        var result = _validator.TestValidate(command);

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorCode(UserValidationCodes.EmailInvalidFormat);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenFullNameEmpty_ShouldHaveFullNameRequired(string? fullName)
    {
        // Arrange
        var command = new CreateOrchardOwnerCommand(
            "valid_user",
            "valid@hqscare.com",
            fullName!,
            null,
            "ValidPassword123!",
            Guid.NewGuid());

        // Act
        var result = _validator.TestValidate(command);

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.FullName)
            .WithErrorCode(UserValidationCodes.FullNameRequired);
    }

    [Test]
    public void Validate_WhenOrchardIdEmpty_ShouldHaveOrchardIdRequired()
    {
        // Arrange
        var command = new CreateOrchardOwnerCommand(
            "valid_user",
            "valid@hqscare.com",
            "Valid Full Name",
            null,
            "ValidPassword123!",
            Guid.Empty);

        // Act
        var result = _validator.TestValidate(command);

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.OrchardId)
            .WithErrorCode(UserValidationCodes.OrchardIdRequired);
    }
}
