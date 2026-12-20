using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Auth.Commands.ConfirmPasswordReset;
using NUnit.Framework;
using HQSCare.Application.Features.Auth.Validation;

namespace HQSCare.Application.UnitTests.Features.Auth;

[TestFixture]
public class ConfirmPasswordResetCommandValidatorTests
{
    private ConfirmPasswordResetCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new ConfirmPasswordResetCommandValidator();
    }

    [Test]
    public void Validate_WhenAllFieldsValid_ShouldNotHaveAnyValidationErrors()
    {
        var command = new ConfirmPasswordResetCommand("user@hqscare.com", "123456", "NewSecurePassword123!");

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenEmailEmpty_ShouldHaveEmailRequired(string? email)
    {
        var command = new ConfirmPasswordResetCommand(email!, "123456", "NewSecurePassword123!");

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorCode(UserValidationCodes.EmailRequired);
    }

    [TestCase("invalid-email")]
    public void Validate_WhenEmailFormatInvalid_ShouldHaveEmailInvalidFormat(string email)
    {
        var command = new ConfirmPasswordResetCommand(email, "123456", "NewSecurePassword123!");

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorCode(UserValidationCodes.EmailInvalidFormat);
    }

    [TestCase(null)]
    [TestCase("")]
    public void Validate_WhenCodeEmpty_ShouldHaveCodeRequired(string? code)
    {
        var command = new ConfirmPasswordResetCommand("user@hqscare.com", code!, "NewSecurePassword123!");

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Code)
            .WithErrorCode(AuthValidationCodes.PasswordResetCodeRequired);
    }

    [TestCase("12345")]
    [TestCase("1234567")]
    [TestCase("abcdef")]
    [TestCase("12345a")]
    public void Validate_WhenCodeFormatInvalid_ShouldHaveCodeInvalidFormat(string code)
    {
        var command = new ConfirmPasswordResetCommand("user@hqscare.com", code, "NewSecurePassword123!");

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Code)
            .WithErrorCode(AuthValidationCodes.PasswordResetCodeInvalidFormat);
    }

    [TestCase(null)]
    [TestCase("")]
    public void Validate_WhenNewPasswordEmpty_ShouldHaveNewPasswordRequired(string? password)
    {
        var command = new ConfirmPasswordResetCommand("user@hqscare.com", "123456", password!);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.NewPassword)
            .WithErrorCode(UserValidationCodes.NewPasswordRequired);
    }

    [TestCase("short")]
    public void Validate_WhenNewPasswordTooShort_ShouldHaveNewPasswordTooShort(string password)
    {
        var command = new ConfirmPasswordResetCommand("user@hqscare.com", "123456", password);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.NewPassword)
            .WithErrorCode(UserValidationCodes.NewPasswordTooShort);
    }
}
