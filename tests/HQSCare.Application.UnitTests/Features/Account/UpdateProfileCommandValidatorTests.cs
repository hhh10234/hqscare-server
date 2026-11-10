using HQSCare.Application.Common.Validation;
using HQSCare.Application.Features.Account.Commands.UpdateProfile;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Features.Account;

[TestFixture]
public class UpdateProfileCommandValidatorTests
{
    private UpdateProfileCommandValidator _validator = null!;

    private static readonly byte[] ValidRowVersion = [1, 2, 3, 4];

    [SetUp]
    public void SetUp()
    {
        _validator = new UpdateProfileCommandValidator();
    }

    [Test]
    public void FullName_WhenEmpty_ReturnsFullNameRequired()
    {
        // Arrange
        var command = new UpdateProfileCommand(string.Empty, "0901234567", ValidRowVersion);

        // Act
        var result = _validator.Validate(command);
        var error = result.Errors.FirstOrDefault(e => e.PropertyName == "FullName");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(error, Is.Not.Null);
            Assert.That(error!.ErrorCode, Is.EqualTo(UserValidationCodes.FullNameRequired));
            Assert.That(error.ErrorMessage, Is.EqualTo("Full name is required."));
        });
    }

    [Test]
    public void FullName_WhenExceeds100Characters_ReturnsFullNameTooLong()
    {
        // Arrange
        var command = new UpdateProfileCommand(new string('a', 101), "0901234567", ValidRowVersion);

        // Act
        var result = _validator.Validate(command);
        var error = result.Errors.FirstOrDefault(e => e.PropertyName == "FullName");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(error, Is.Not.Null);
            Assert.That(error!.ErrorCode, Is.EqualTo(UserValidationCodes.FullNameTooLong));
            Assert.That(error.ErrorMessage, Is.EqualTo("Full name must not exceed 100 characters."));
        });
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void PhoneNumber_WhenNullOrWhitespace_HasNoErrors(string? phoneNumber)
    {
        // Arrange
        var command = new UpdateProfileCommand("Valid Name", phoneNumber, ValidRowVersion);

        // Act
        var result = _validator.Validate(command);
        var phoneErrors = result.Errors.Where(e => e.PropertyName == "PhoneNumber").ToList();

        // Assert
        Assert.That(phoneErrors, Is.Empty);
    }

    [TestCase("  0901234567  ")]
    [TestCase("  +84901234567  ")]
    public void PhoneNumber_WhenPaddedValidNumber_HasNoErrors(string phoneNumber)
    {
        var result = _validator.Validate(new UpdateProfileCommand("Valid Name", phoneNumber, ValidRowVersion));
        Assert.That(result.Errors.Where(e => e.PropertyName == "PhoneNumber"), Is.Empty);
    }

    [Test]
    public void PhoneNumber_WhenExceeds20Characters_ReturnsPhoneNumberTooLong()
    {
        // Arrange
        var command = new UpdateProfileCommand("Valid Name", new string('1', 21), ValidRowVersion);

        // Act
        var result = _validator.Validate(command);
        var error = result.Errors.FirstOrDefault(e => e.PropertyName == "PhoneNumber");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(error, Is.Not.Null);
            Assert.That(error!.ErrorCode, Is.EqualTo(UserValidationCodes.PhoneNumberTooLong));
            Assert.That(error.ErrorMessage, Is.EqualTo("Phone number must not exceed 20 characters."));
        });
    }

    [Test]
    public void PhoneNumber_WhenInvalidFormat_ReturnsPhoneNumberInvalidFormat()
    {
        // Arrange
        var command = new UpdateProfileCommand("Valid Name", "invalid_phone", ValidRowVersion);

        // Act
        var result = _validator.Validate(command);
        var error = result.Errors.FirstOrDefault(e => e.PropertyName == "PhoneNumber");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(error, Is.Not.Null);
            Assert.That(error!.ErrorCode, Is.EqualTo(UserValidationCodes.PhoneNumberInvalidFormat));
            Assert.That(error.ErrorMessage, Is.EqualTo("Phone number format is invalid."));
        });
    }

    [Test]
    public void RowVersion_WhenNull_ReturnsRowVersionRequired()
    {
        // Arrange
        var command = new UpdateProfileCommand("Valid Name", "0901234567", null);

        // Act
        var result = _validator.Validate(command);
        var error = result.Errors.FirstOrDefault(e => e.PropertyName == "RowVersion");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(error, Is.Not.Null);
            Assert.That(error!.ErrorCode, Is.EqualTo(UserValidationCodes.RowVersionRequired));
            Assert.That(error.ErrorMessage, Is.EqualTo("Row version is required."));
        });
    }

    [Test]
    public void RowVersion_WhenEmpty_ReturnsRowVersionRequired()
    {
        // Arrange
        var command = new UpdateProfileCommand("Valid Name", "0901234567", []);

        // Act
        var result = _validator.Validate(command);
        var error = result.Errors.FirstOrDefault(e => e.PropertyName == "RowVersion");

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(error, Is.Not.Null);
            Assert.That(error!.ErrorCode, Is.EqualTo(UserValidationCodes.RowVersionRequired));
            Assert.That(error.ErrorMessage, Is.EqualTo("Row version is required."));
        });
    }

    [Test]
    public void UpdateProfile_WhenAllFieldsValid_HasNoErrors()
    {
        // Arrange
        var command = new UpdateProfileCommand("Valid Name", "0901234567", ValidRowVersion);

        // Act
        var result = _validator.Validate(command);

        // Assert
        Assert.That(result.IsValid, Is.True);
    }
}
