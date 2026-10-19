using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Auth.Commands.Register;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Auth;

[TestFixture]
public class RegisterCommandValidatorTests
{
    private static readonly string[] ExpectedAllCodes =
    [
        UserValidationCodes.PasswordRequired,
        UserValidationCodes.PasswordTooShort,
        UserValidationCodes.PasswordMissingUppercase,
        UserValidationCodes.PasswordMissingLowercase,
        UserValidationCodes.PasswordMissingDigit,
        UserValidationCodes.PasswordMissingSpecialChar
    ];

    private static readonly string[] ExpectedAllMessages =
    [
        "Password is required.",
        "Password must be at least 8 characters long.",
        "Password must contain at least one uppercase letter.",
        "Password must contain at least one lowercase letter.",
        "Password must contain at least one digit.",
        "Password must contain at least one special character."
    ];

    private static readonly string[] ExpectedTooShortCodes = [UserValidationCodes.PasswordTooShort];
    private static readonly string[] ExpectedTooShortMessages = ["Password must be at least 8 characters long."];

    private static readonly string[] ExpectedMissingUppercaseCodes = [UserValidationCodes.PasswordMissingUppercase];
    private static readonly string[] ExpectedMissingUppercaseMessages = ["Password must contain at least one uppercase letter."];

    private static readonly string[] ExpectedMissingLowercaseCodes = [UserValidationCodes.PasswordMissingLowercase];
    private static readonly string[] ExpectedMissingLowercaseMessages = ["Password must contain at least one lowercase letter."];

    private static readonly string[] ExpectedMissingDigitCodes = [UserValidationCodes.PasswordMissingDigit];
    private static readonly string[] ExpectedMissingDigitMessages = ["Password must contain at least one digit."];

    private static readonly string[] ExpectedMissingSpecialCharCodes = [UserValidationCodes.PasswordMissingSpecialChar];
    private static readonly string[] ExpectedMissingSpecialCharMessages = ["Password must contain at least one special character."];

    private RegisterCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new RegisterCommandValidator();
    }

    [Test]
    public void Password_WhenEmpty_ReturnsAllSixPasswordErrors()
    {
        // Arrange
        var command = new RegisterCommand(
            Email: "valid@hqscare.com",
            Password: string.Empty,
            FullName: "Valid User",
            PhoneNumber: "0912345678");

        // Act
        var result = _validator.Validate(command);
        var passwordFailures = result.Errors.Where(e => e.PropertyName == "Password").ToList();
        var actualCodes = passwordFailures.Select(e => e.ErrorCode).ToList();
        var actualMessages = passwordFailures.Select(e => e.ErrorMessage).ToList();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(actualCodes, Is.EquivalentTo(ExpectedAllCodes));
            Assert.That(actualMessages, Is.EquivalentTo(ExpectedAllMessages));
        });
    }

    [Test]
    public void Password_WhenTooShort_ReturnsOnlyPasswordTooShort()
    {
        // Arrange: 7 characters (has uppercase, lowercase, digit, special char)
        var command = new RegisterCommand(
            Email: "valid@hqscare.com",
            Password: "Abc!123",
            FullName: "Valid User",
            PhoneNumber: "0912345678");

        // Act
        var result = _validator.Validate(command);
        var passwordFailures = result.Errors.Where(e => e.PropertyName == "Password").ToList();
        var actualCodes = passwordFailures.Select(e => e.ErrorCode).ToList();
        var actualMessages = passwordFailures.Select(e => e.ErrorMessage).ToList();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(actualCodes, Is.EquivalentTo(ExpectedTooShortCodes));
            Assert.That(actualMessages, Is.EquivalentTo(ExpectedTooShortMessages));
        });
    }

    [Test]
    public void Password_WhenMissingUppercase_ReturnsOnlyPasswordMissingUppercase()
    {
        // Arrange: >= 8 chars, lowercase, digit, special, but no uppercase
        var command = new RegisterCommand(
            Email: "valid@hqscare.com",
            Password: "password123!",
            FullName: "Valid User",
            PhoneNumber: "0912345678");

        // Act
        var result = _validator.Validate(command);
        var passwordFailures = result.Errors.Where(e => e.PropertyName == "Password").ToList();
        var actualCodes = passwordFailures.Select(e => e.ErrorCode).ToList();
        var actualMessages = passwordFailures.Select(e => e.ErrorMessage).ToList();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(actualCodes, Is.EquivalentTo(ExpectedMissingUppercaseCodes));
            Assert.That(actualMessages, Is.EquivalentTo(ExpectedMissingUppercaseMessages));
        });
    }

    [Test]
    public void Password_WhenMissingLowercase_ReturnsOnlyPasswordMissingLowercase()
    {
        // Arrange: >= 8 chars, uppercase, digit, special, but no lowercase
        var command = new RegisterCommand(
            Email: "valid@hqscare.com",
            Password: "PASSWORD123!",
            FullName: "Valid User",
            PhoneNumber: "0912345678");

        // Act
        var result = _validator.Validate(command);
        var passwordFailures = result.Errors.Where(e => e.PropertyName == "Password").ToList();
        var actualCodes = passwordFailures.Select(e => e.ErrorCode).ToList();
        var actualMessages = passwordFailures.Select(e => e.ErrorMessage).ToList();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(actualCodes, Is.EquivalentTo(ExpectedMissingLowercaseCodes));
            Assert.That(actualMessages, Is.EquivalentTo(ExpectedMissingLowercaseMessages));
        });
    }

    [Test]
    public void Password_WhenMissingDigit_ReturnsOnlyPasswordMissingDigit()
    {
        // Arrange: >= 8 chars, uppercase, lowercase, special, but no digit
        var command = new RegisterCommand(
            Email: "valid@hqscare.com",
            Password: "PasswordSpecial!",
            FullName: "Valid User",
            PhoneNumber: "0912345678");

        // Act
        var result = _validator.Validate(command);
        var passwordFailures = result.Errors.Where(e => e.PropertyName == "Password").ToList();
        var actualCodes = passwordFailures.Select(e => e.ErrorCode).ToList();
        var actualMessages = passwordFailures.Select(e => e.ErrorMessage).ToList();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(actualCodes, Is.EquivalentTo(ExpectedMissingDigitCodes));
            Assert.That(actualMessages, Is.EquivalentTo(ExpectedMissingDigitMessages));
        });
    }

    [Test]
    public void Password_WhenMissingSpecialChar_ReturnsOnlyPasswordMissingSpecialChar()
    {
        // Arrange: >= 8 chars, uppercase, lowercase, digit, but no special character
        var command = new RegisterCommand(
            Email: "valid@hqscare.com",
            Password: "Password123",
            FullName: "Valid User",
            PhoneNumber: "0912345678");

        // Act
        var result = _validator.Validate(command);
        var passwordFailures = result.Errors.Where(e => e.PropertyName == "Password").ToList();
        var actualCodes = passwordFailures.Select(e => e.ErrorCode).ToList();
        var actualMessages = passwordFailures.Select(e => e.ErrorMessage).ToList();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(actualCodes, Is.EquivalentTo(ExpectedMissingSpecialCharCodes));
            Assert.That(actualMessages, Is.EquivalentTo(ExpectedMissingSpecialCharMessages));
        });
    }

    [Test]
    public void Password_WhenValid_ReturnsNoPasswordErrors()
    {
        // Arrange: Valid password satisfying all 6 rules
        var command = new RegisterCommand(
            Email: "valid@hqscare.com",
            Password: "ValidAdmin@123",
            FullName: "Valid User",
            PhoneNumber: "0912345678");

        // Act
        var result = _validator.Validate(command);
        var passwordFailures = result.Errors.Where(e => e.PropertyName == "Password").ToList();

        // Assert
        Assert.That(passwordFailures, Is.Empty);
    }

    [Test]
    public void ValidatePassword_WhenEmpty_ReturnsFalseWithAllSixErrors()
    {
        // Act
        var isValid = PasswordValidationExtensions.ValidatePassword(string.Empty, out var errors);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(isValid, Is.False);
            Assert.That(errors, Is.EquivalentTo(ExpectedAllMessages));
        });
    }

    [Test]
    public void ValidatePassword_WhenTooShort_ReturnsFalseWithOnlyTooShortError()
    {
        // Act
        var isValid = PasswordValidationExtensions.ValidatePassword("Abc!123", out var errors);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(isValid, Is.False);
            Assert.That(errors, Is.EquivalentTo(ExpectedTooShortMessages));
        });
    }

    [Test]
    public void ValidatePassword_WhenMissingUppercase_ReturnsFalseWithOnlyMissingUppercaseError()
    {
        // Act
        var isValid = PasswordValidationExtensions.ValidatePassword("password123!", out var errors);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(isValid, Is.False);
            Assert.That(errors, Is.EquivalentTo(ExpectedMissingUppercaseMessages));
        });
    }

    [Test]
    public void ValidatePassword_WhenMissingLowercase_ReturnsFalseWithOnlyMissingLowercaseError()
    {
        // Act
        var isValid = PasswordValidationExtensions.ValidatePassword("PASSWORD123!", out var errors);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(isValid, Is.False);
            Assert.That(errors, Is.EquivalentTo(ExpectedMissingLowercaseMessages));
        });
    }

    [Test]
    public void ValidatePassword_WhenMissingDigit_ReturnsFalseWithOnlyMissingDigitError()
    {
        // Act
        var isValid = PasswordValidationExtensions.ValidatePassword("PasswordSpecial!", out var errors);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(isValid, Is.False);
            Assert.That(errors, Is.EquivalentTo(ExpectedMissingDigitMessages));
        });
    }

    [Test]
    public void ValidatePassword_WhenMissingSpecialChar_ReturnsFalseWithOnlyMissingSpecialCharError()
    {
        // Act
        var isValid = PasswordValidationExtensions.ValidatePassword("Password123", out var errors);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(isValid, Is.False);
            Assert.That(errors, Is.EquivalentTo(ExpectedMissingSpecialCharMessages));
        });
    }

    [Test]
    public void ValidatePassword_WhenValid_ReturnsTrueWithNoErrors()
    {
        // Act
        var isValid = PasswordValidationExtensions.ValidatePassword("ValidAdmin@123", out var errors);

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(isValid, Is.True);
            Assert.That(errors, Is.Empty);
        });
    }
}
