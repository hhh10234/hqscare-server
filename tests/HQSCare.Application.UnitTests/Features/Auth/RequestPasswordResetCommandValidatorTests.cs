using FluentValidation.TestHelper;
using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Auth.Commands.RequestPasswordReset;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Auth;

[TestFixture]
public class RequestPasswordResetCommandValidatorTests
{
    private RequestPasswordResetCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new RequestPasswordResetCommandValidator();
    }

    [Test]
    public void Validate_WhenEmailIsValid_ShouldNotHaveAnyValidationErrors()
    {
        var command = new RequestPasswordResetCommand("user@hqscare.com");

        var result = _validator.TestValidate(command);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void Validate_WhenEmailEmpty_ShouldHaveEmailRequired(string? email)
    {
        var command = new RequestPasswordResetCommand(email!);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorCode(UserValidationCodes.EmailRequired);
    }

    [TestCase("invalid-email")]
    [TestCase("@hqscare.com")]
    [TestCase("user@")]
    public void Validate_WhenEmailFormatInvalid_ShouldHaveEmailInvalidFormat(string email)
    {
        var command = new RequestPasswordResetCommand(email);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorCode(UserValidationCodes.EmailInvalidFormat);
    }

    [Test]
    public void Validate_WhenEmailTooLong_ShouldHaveEmailTooLong()
    {
        var longEmail = new string('a', 250) + "@hqscare.com";
        var command = new RequestPasswordResetCommand(longEmail);

        var result = _validator.TestValidate(command);

        result.ShouldHaveValidationErrorFor(x => x.Email)
            .WithErrorCode(UserValidationCodes.EmailTooLong);
    }
}
