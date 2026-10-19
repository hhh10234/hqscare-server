using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Account.Commands.ChangePassword;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Account;

[TestFixture]
public class ChangePasswordCommandValidatorTests
{
    private const string NonEmptyCurrentPassword = "OldCurrentPassword123!";

    private static readonly string[] ExpectedAllCodes =
    [
        UserValidationCodes.NewPasswordRequired,
        UserValidationCodes.NewPasswordTooShort,
        UserValidationCodes.NewPasswordMissingUppercase,
        UserValidationCodes.NewPasswordMissingLowercase,
        UserValidationCodes.NewPasswordMissingDigit,
        UserValidationCodes.NewPasswordMissingSpecialChar
    ];

    private static readonly string[] ExpectedAllMessages =
    [
        "New password is required.",
        "New password must be at least 8 characters long.",
        "New password must contain at least one uppercase letter.",
        "New password must contain at least one lowercase letter.",
        "New password must contain at least one digit.",
        "New password must contain at least one special character."
    ];

    private static readonly string[] ExpectedTooShortCodes = [UserValidationCodes.NewPasswordTooShort];
    private static readonly string[] ExpectedTooShortMessages = ["New password must be at least 8 characters long."];

    private static readonly string[] ExpectedMissingUppercaseCodes = [UserValidationCodes.NewPasswordMissingUppercase];
    private static readonly string[] ExpectedMissingUppercaseMessages = ["New password must contain at least one uppercase letter."];

    private static readonly string[] ExpectedMissingLowercaseCodes = [UserValidationCodes.NewPasswordMissingLowercase];
    private static readonly string[] ExpectedMissingLowercaseMessages = ["New password must contain at least one lowercase letter."];

    private static readonly string[] ExpectedMissingDigitCodes = [UserValidationCodes.NewPasswordMissingDigit];
    private static readonly string[] ExpectedMissingDigitMessages = ["New password must contain at least one digit."];

    private static readonly string[] ExpectedMissingSpecialCharCodes = [UserValidationCodes.NewPasswordMissingSpecialChar];
    private static readonly string[] ExpectedMissingSpecialCharMessages = ["New password must contain at least one special character."];

    private static readonly string[] ExpectedSameAsCurrentCodes = [UserValidationCodes.NewPasswordSameAsCurrent];
    private static readonly string[] ExpectedSameAsCurrentMessages = ["New password must be different from current password."];

    private ChangePasswordCommandValidator _validator = null!;

    [SetUp]
    public void SetUp()
    {
        _validator = new ChangePasswordCommandValidator();
    }

    [Test]
    public void NewPassword_WhenEmpty_ReturnsAllSixNewPasswordErrors()
    {
        // Arrange
        var command = new ChangePasswordCommand(
            CurrentPassword: NonEmptyCurrentPassword,
            NewPassword: string.Empty);

        // Act
        var result = _validator.Validate(command);
        var failures = result.Errors.Where(e => e.PropertyName == "NewPassword").ToList();
        var actualCodes = failures.Select(e => e.ErrorCode).ToList();
        var actualMessages = failures.Select(e => e.ErrorMessage).ToList();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(actualCodes, Is.EquivalentTo(ExpectedAllCodes));
            Assert.That(actualMessages, Is.EquivalentTo(ExpectedAllMessages));
        });
    }

    [Test]
    public void NewPassword_WhenTooShort_ReturnsOnlyNewPasswordTooShort()
    {
        // Arrange: 7 characters (has uppercase, lowercase, digit, special char)
        var command = new ChangePasswordCommand(
            CurrentPassword: NonEmptyCurrentPassword,
            NewPassword: "Abc!123");

        // Act
        var result = _validator.Validate(command);
        var failures = result.Errors.Where(e => e.PropertyName == "NewPassword").ToList();
        var actualCodes = failures.Select(e => e.ErrorCode).ToList();
        var actualMessages = failures.Select(e => e.ErrorMessage).ToList();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(actualCodes, Is.EquivalentTo(ExpectedTooShortCodes));
            Assert.That(actualMessages, Is.EquivalentTo(ExpectedTooShortMessages));
        });
    }

    [Test]
    public void NewPassword_WhenMissingUppercase_ReturnsOnlyNewPasswordMissingUppercase()
    {
        // Arrange: >= 8 chars, lowercase, digit, special, but no uppercase
        var command = new ChangePasswordCommand(
            CurrentPassword: NonEmptyCurrentPassword,
            NewPassword: "password123!");

        // Act
        var result = _validator.Validate(command);
        var failures = result.Errors.Where(e => e.PropertyName == "NewPassword").ToList();
        var actualCodes = failures.Select(e => e.ErrorCode).ToList();
        var actualMessages = failures.Select(e => e.ErrorMessage).ToList();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(actualCodes, Is.EquivalentTo(ExpectedMissingUppercaseCodes));
            Assert.That(actualMessages, Is.EquivalentTo(ExpectedMissingUppercaseMessages));
        });
    }

    [Test]
    public void NewPassword_WhenMissingLowercase_ReturnsOnlyNewPasswordMissingLowercase()
    {
        // Arrange: >= 8 chars, uppercase, digit, special, but no lowercase
        var command = new ChangePasswordCommand(
            CurrentPassword: NonEmptyCurrentPassword,
            NewPassword: "PASSWORD123!");

        // Act
        var result = _validator.Validate(command);
        var failures = result.Errors.Where(e => e.PropertyName == "NewPassword").ToList();
        var actualCodes = failures.Select(e => e.ErrorCode).ToList();
        var actualMessages = failures.Select(e => e.ErrorMessage).ToList();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(actualCodes, Is.EquivalentTo(ExpectedMissingLowercaseCodes));
            Assert.That(actualMessages, Is.EquivalentTo(ExpectedMissingLowercaseMessages));
        });
    }

    [Test]
    public void NewPassword_WhenMissingDigit_ReturnsOnlyNewPasswordMissingDigit()
    {
        // Arrange: >= 8 chars, uppercase, lowercase, special, but no digit
        var command = new ChangePasswordCommand(
            CurrentPassword: NonEmptyCurrentPassword,
            NewPassword: "PasswordSpecial!");

        // Act
        var result = _validator.Validate(command);
        var failures = result.Errors.Where(e => e.PropertyName == "NewPassword").ToList();
        var actualCodes = failures.Select(e => e.ErrorCode).ToList();
        var actualMessages = failures.Select(e => e.ErrorMessage).ToList();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(actualCodes, Is.EquivalentTo(ExpectedMissingDigitCodes));
            Assert.That(actualMessages, Is.EquivalentTo(ExpectedMissingDigitMessages));
        });
    }

    [Test]
    public void NewPassword_WhenMissingSpecialChar_ReturnsOnlyNewPasswordMissingSpecialChar()
    {
        // Arrange: >= 8 chars, uppercase, lowercase, digit, but no special character
        var command = new ChangePasswordCommand(
            CurrentPassword: NonEmptyCurrentPassword,
            NewPassword: "Password123");

        // Act
        var result = _validator.Validate(command);
        var failures = result.Errors.Where(e => e.PropertyName == "NewPassword").ToList();
        var actualCodes = failures.Select(e => e.ErrorCode).ToList();
        var actualMessages = failures.Select(e => e.ErrorMessage).ToList();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(actualCodes, Is.EquivalentTo(ExpectedMissingSpecialCharCodes));
            Assert.That(actualMessages, Is.EquivalentTo(ExpectedMissingSpecialCharMessages));
        });
    }

    [Test]
    public void NewPassword_WhenSameAsCurrent_ReturnsOnlyNewPasswordSameAsCurrent()
    {
        // Arrange: Valid password satisfying all format rules but equal to CurrentPassword
        var currentPassword = "SamePassword123!";
        var command = new ChangePasswordCommand(
            CurrentPassword: currentPassword,
            NewPassword: currentPassword);

        // Act
        var result = _validator.Validate(command);
        var failures = result.Errors.Where(e => e.PropertyName == "NewPassword").ToList();
        var actualCodes = failures.Select(e => e.ErrorCode).ToList();
        var actualMessages = failures.Select(e => e.ErrorMessage).ToList();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(actualCodes, Is.EquivalentTo(ExpectedSameAsCurrentCodes));
            Assert.That(actualMessages, Is.EquivalentTo(ExpectedSameAsCurrentMessages));
        });
    }

    [Test]
    public void NewPassword_WhenValid_ReturnsNoNewPasswordErrors()
    {
        // Arrange: Valid password different from CurrentPassword
        var command = new ChangePasswordCommand(
            CurrentPassword: NonEmptyCurrentPassword,
            NewPassword: "ValidNewPassword@123");

        // Act
        var result = _validator.Validate(command);
        var failures = result.Errors.Where(e => e.PropertyName == "NewPassword").ToList();

        // Assert
        Assert.That(failures, Is.Empty);
    }

    [Test]
    public void NewPassword_WhenBothPasswordsEmpty_DoesNotContainSameAsCurrent()
    {
        // Arrange: Both CurrentPassword and NewPassword are empty
        var command = new ChangePasswordCommand(
            CurrentPassword: string.Empty,
            NewPassword: string.Empty);

        // Act
        var result = _validator.Validate(command);
        var failures = result.Errors.Where(e => e.PropertyName == "NewPassword").ToList();
        var actualCodes = failures.Select(e => e.ErrorCode).ToList();

        // Assert: When newPassword is empty, SameAsCurrent rule must NOT fire
        Assert.That(actualCodes, Does.Not.Contain(UserValidationCodes.NewPasswordSameAsCurrent));
    }

    [Test]
    public void NewPassword_WhenBothPasswordsNull_DoesNotContainSameAsCurrent()
    {
        // Arrange: Both CurrentPassword and NewPassword are null
        var command = new ChangePasswordCommand(
            CurrentPassword: null!,
            NewPassword: null!);

        // Act
        var result = _validator.Validate(command);
        var failures = result.Errors.Where(e => e.PropertyName == "NewPassword").ToList();
        var actualCodes = failures.Select(e => e.ErrorCode).ToList();

        // Assert: When newPassword is null, SameAsCurrent rule must NOT fire
        Assert.That(actualCodes, Does.Not.Contain(UserValidationCodes.NewPasswordSameAsCurrent));
    }
}
