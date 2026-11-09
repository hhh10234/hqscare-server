using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Auth.Commands.Login;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Auth;

[TestFixture]
public class LoginCommandValidatorTests
{
    private LoginCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new LoginCommandValidator();
    }

    [Test]
    public void Validate_WhenCommandIsValid_ShouldNotHaveAnyValidationErrors()
    {
        // Arrange
        var command = new LoginCommand("valid_user.01", "Password123!");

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
        var command = new LoginCommand(username!, "Password123!");

        // Act
        var result = _validator.TestValidate(command);

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.Identifier)
            .WithErrorCode(UserValidationCodes.IdentifierRequired);
    }

    [TestCase("ab")]
    public void Validate_WhenUsernameTooShort_ShouldHaveUsernameTooShort(string username)
    {
        // Arrange
        var command = new LoginCommand(username, "Password123!");

        // Act
        var result = _validator.TestValidate(command);

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.Identifier)
            .WithErrorCode(UserValidationCodes.IdentifierTooShort);
    }

    [Test]
    public void Validate_WhenUsernameTooLong_ShouldHaveUsernameTooLong()
    {
        // Arrange
        var longUsername = new string('a', 51);
        var command = new LoginCommand(longUsername, "Password123!");

        // Act
        var result = _validator.TestValidate(command);

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.Identifier)
            .WithErrorCode(UserValidationCodes.IdentifierTooLong);
    }

    [TestCase("user name")]
    [TestCase("user@")]
    public void Validate_WhenUsernameInvalidFormat_ShouldHaveUsernameInvalidFormat(string username)
    {
        // Arrange
        var command = new LoginCommand(username, "Password123!");

        // Act
        var result = _validator.TestValidate(command);

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.Identifier)
            .WithErrorCode(UserValidationCodes.IdentifierInvalidFormat);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenPasswordEmpty_ShouldHavePasswordRequired(string? password)
    {
        // Arrange
        var command = new LoginCommand("valid_user", password!);

        // Act
        var result = _validator.TestValidate(command);

        // Assert
        result.ShouldHaveValidationErrorFor(x => x.Password)
            .WithErrorCode(UserValidationCodes.PasswordRequired);
    }
}
